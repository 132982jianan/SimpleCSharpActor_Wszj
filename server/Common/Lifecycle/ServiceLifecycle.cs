using Common.Actor;
using Common.Di;
using Common.Service;
using Serilog;

namespace Common.Lifecycle;

/// <summary>统一三阶段服务生命周期调度器（按 ServiceOrder 正序启动、严格逆序优雅停机）</summary>
public sealed class ServiceLifecycle
{
    private readonly DiContainer _container;
    private List<IService> _orderedServices = new();

    public ServiceLifecycle(DiContainer diContainer)
    {
        _container = diContainer;
    }

    public async Task InitAsync()
    {
        _orderedServices = _container.GetAllServices()
            .OrderBy(service => (int)service.Order)
            .ToList();

        foreach (var service in _orderedServices)
        {
            Serilog.Log.Debug("Service.OnInitAsync -> {ServiceName} (Order={Order})", service.GetType().Name, service.Order);
            await service.OnInitAsync();
        }
        Serilog.Log.Information("ServiceLifecycle 阶段一初始化完成: 共 {Count} 个服务", _orderedServices.Count);
    }

    public async Task StartAsync()
    {
        var actorManager = _container.MustGet<ActorManager>();
        var actorHandlers = _container.GetAllActorHandlers();
        foreach (var actorHandler in actorHandlers)
        {
            actorHandler.RegisterHandlers(actorManager);
            Serilog.Log.Information("已注册 ActorHandler: {HandlerName}", actorHandler.GetType().Name);
        }

        foreach (var service in _orderedServices)
        {
            Serilog.Log.Debug("Service.OnAfterInitAsync -> {ServiceName}", service.GetType().Name);
            await service.OnAfterInitAsync();
        }
        Serilog.Log.Information("ServiceLifecycle 阶段二启动完成: services={Services}, actorHandlers={Handlers}",
            _orderedServices.Count, actorHandlers.Count);
    }

    public async Task ShutdownAsync()
    {
        for (var serviceIndex = _orderedServices.Count - 1; serviceIndex >= 0; serviceIndex--)
        {
            var service = _orderedServices[serviceIndex];
            try
            {
                Serilog.Log.Information("Service.OnShutdownAsync -> {ServiceName}", service.GetType().Name);
                await service.OnShutdownAsync();
            }
            catch (Exception exception)
            {
                Serilog.Log.Error(exception, "服务 {ServiceName} 优雅停机异常", service.GetType().Name);
            }
        }
    }
}
