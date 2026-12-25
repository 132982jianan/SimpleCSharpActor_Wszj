using System.Collections.Concurrent;
using System.Reflection;
using Common.Service;
using Serilog;

namespace Common.Di;

/// <summary>
/// 轻量级声明式自动依赖注入容器（1:1 对标 SimpleRustActor di::Container）：
/// - 各节点 XxxStart 显式注册全部单例 Bean、IService 与 IActorHandler；
/// - InjectAllAndValidate() 一次性通过反射填充全部 [Inject] 字段/属性并做零缺失/零重复强校验；
/// - 原生支持 Service 间循环依赖，并支持单元测试独立校验五类节点完整依赖图。
/// </summary>
public sealed class DiContainer
{
    private readonly ConcurrentDictionary<Type, object> _typeMap = new();
    private readonly List<object> _beans = new();
    private readonly List<IService> _services = new();
    private readonly List<IActorHandler> _actorHandlers = new();
    private readonly object _listLock = new();

    public static DiContainer Global { get; } = new();

    private void InsertBean(Type beanType, object beanInstance)
    {
        if (!_typeMap.TryAdd(beanType, beanInstance))
        {
            throw new InvalidOperationException($"DI 容器重复注册单例 Bean: {beanType.FullName}");
        }
    }

    /// <summary>注册普通单例 Bean（自动参与 [Inject] 字段/属性注入）</summary>
    public DiContainer Provide<T>(T beanInstance) where T : class
    {
        InsertBean(typeof(T), beanInstance);
        lock (_listLock)
        {
            _beans.Add(beanInstance);
        }
        return this;
    }

    /// <summary>注册带三阶段生命周期的 IService 单例（自动参与 [Inject] 注入与启停调度）</summary>
    public DiContainer ProvideService<T>(T serviceInstance) where T : class, IService
    {
        InsertBean(typeof(T), serviceInstance);
        lock (_listLock)
        {
            _beans.Add(serviceInstance);
            _services.Add(serviceInstance);
        }
        return this;
    }

    /// <summary>注册实现 IActorHandler 的消息绑定器（自动参与 [Inject] 注入与邮箱注册）</summary>
    public DiContainer ProvideActorHandler<T>(T actorHandler) where T : class, IActorHandler
    {
        InsertBean(typeof(T), actorHandler);
        lock (_listLock)
        {
            _beans.Add(actorHandler);
            _actorHandlers.Add(actorHandler);
        }
        return this;
    }

    /// <summary>登记非类型键索引的只读组件（如客户端请求 Handler / HTTP Controller）使其接受 [Inject] 注入</summary>
    public DiContainer RegisterInjectable(object injectableInstance)
    {
        lock (_listLock)
        {
            _beans.Add(injectableInstance);
        }
        return this;
    }

    /// <summary>按类型解析已注册单例，不存在则抛异常</summary>
    public T MustGet<T>() where T : class
    {
        if (_typeMap.TryGetValue(typeof(T), out var beanInstance))
        {
            return (T)beanInstance;
        }
        throw new InvalidOperationException($"DI 容器未找到类型: {typeof(T).FullName}");
    }

    /// <summary>尝试按类型解析已注册单例</summary>
    public T? TryGet<T>() where T : class
    {
        return _typeMap.TryGetValue(typeof(T), out var beanInstance) ? (T)beanInstance : null;
    }

    /// <summary>返回当前已注册 Bean / IService / IActorHandler 数量统计</summary>
    public (int BeanCount, int ServiceCount, int ActorHandlerCount) SnapshotCounts()
    {
        lock (_listLock)
        {
            return (_beans.Count, _services.Count, _actorHandlers.Count);
        }
    }

    public IReadOnlyList<IService> GetAllServices()
    {
        lock (_listLock)
        {
            return _services.ToList();
        }
    }

    public IReadOnlyList<IActorHandler> GetAllActorHandlers()
    {
        lock (_listLock)
        {
            return _actorHandlers.ToList();
        }
    }

    /// <summary>一次性反射注入全部已登记 Bean 的 [Inject] 字段与属性，若缺失任意依赖则汇总抛错</summary>
    public void InjectAllAndValidate()
    {
        List<object> beanSnapshot;
        lock (_listLock)
        {
            beanSnapshot = _beans.ToList();
        }

        var missingErrors = new List<string>();
        var injectedCount = 0;

        foreach (var beanInstance in beanSnapshot)
        {
            var beanType = beanInstance.GetType();
            for (var currentType = beanType; currentType is not null && currentType != typeof(object); currentType = currentType.BaseType)
            {
                const BindingFlags bindingFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                foreach (var fieldInfo in currentType.GetFields(bindingFlags))
                {
                    if (fieldInfo.GetCustomAttribute<InjectAttribute>() is null)
                    {
                        continue;
                    }
                    if (_typeMap.TryGetValue(fieldInfo.FieldType, out var dependency))
                    {
                        fieldInfo.SetValue(beanInstance, dependency);
                        injectedCount++;
                    }
                    else
                    {
                        missingErrors.Add($"{beanType.Name}.{fieldInfo.Name} 缺少依赖 {fieldInfo.FieldType.Name}");
                    }
                }

                foreach (var propertyInfo in currentType.GetProperties(bindingFlags))
                {
                    if (propertyInfo.GetCustomAttribute<InjectAttribute>() is null)
                    {
                        continue;
                    }
                    if (!propertyInfo.CanWrite)
                    {
                        missingErrors.Add($"{beanType.Name}.{propertyInfo.Name} 标记了 [Inject] 但不可写");
                        continue;
                    }
                    if (_typeMap.TryGetValue(propertyInfo.PropertyType, out var dependency))
                    {
                        propertyInfo.SetValue(beanInstance, dependency);
                        injectedCount++;
                    }
                    else
                    {
                        missingErrors.Add($"{beanType.Name}.{propertyInfo.Name} 缺少依赖 {propertyInfo.PropertyType.Name}");
                    }
                }
            }
        }

        if (missingErrors.Count > 0)
        {
            throw new InvalidOperationException("DI 装配校验失败，存在未注册依赖:\n  - " + string.Join("\n  - ", missingErrors));
        }

        Serilog.Log.Information("DI 容器装配与完整性校验通过: beans={BeanCount}, services={ServiceCount}, actorHandlers={HandlerCount}, injected={InjectedCount}",
            beanSnapshot.Count, _services.Count, _actorHandlers.Count, injectedCount);
    }

    /// <summary>清空容器（仅用于单元测试隔离）</summary>
    public void Clear()
    {
        _typeMap.Clear();
        lock (_listLock)
        {
            _beans.Clear();
            _services.Clear();
            _actorHandlers.Clear();
        }
    }
}
