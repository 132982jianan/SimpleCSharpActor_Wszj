using Common.Service;
using Serilog;

namespace Common.Modules.Event;

/*
 功能：进程内同步顺序异步事件总线服务（不跨线程，保持调用方 Actor 串行语义；按 listenerKey 防重复订阅，并支持可选错误隔离避免单一模块异常中断主链路）。
 */
public sealed class EventService : IService
{
    private sealed record ListenerEntry(string Key, Func<IEventData, Task> Handler);

    private readonly Dictionary<Type, List<ListenerEntry>> _listeners = new();
    private readonly object _lock = new();

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Event;
        }
    }

    /*
     功能：（各业务 Service 初始化 -> EventService）按事件类型与唯一 listenerKey 注册异步监听器，禁止重复订阅。
     */
    public void Subscribe<TEvent>(string listenerKey, Func<TEvent, Task> eventHandler) where TEvent : class, IEventData
    {
        lock (_lock)
        {
            // 1. 获取或初始化该事件类型对应的监听器列表
            if (!_listeners.TryGetValue(typeof(TEvent), out var listenerList))
            {
                listenerList = new List<ListenerEntry>();
                _listeners[typeof(TEvent)] = listenerList;
            }

            // 2. 校验 listenerKey 唯一性，阻止同一模块重复注册
            if (listenerList.Any(listenerEntry => listenerEntry.Key == listenerKey))
            {
                throw new InvalidOperationException($"EventService 重复订阅事件 {typeof(TEvent).Name}: key={listenerKey}");
            }

            // 3. 包装强类型异步委托并追加到订阅列表
            listenerList.Add(new ListenerEntry(listenerKey, rawEventData => eventHandler((TEvent)rawEventData)));
        }
    }

    /*
     功能：（本节点业务 Service / Actor -> EventService）按订阅顺序串行触发事件监听器，支持可选错误隔离回调。
     */
    public async Task PublishAsync<TEvent>(TEvent eventData, Action<string, Exception>? onListenerFailure = null)
        where TEvent : class, IEventData
    {
        // 1. 加锁拷贝当前事件类型的监听器快照，避免派发期间修改集合
        List<ListenerEntry>? listenerSnapshot;
        lock (_lock)
        {
            listenerSnapshot = _listeners.TryGetValue(typeof(TEvent), out var listenerList) ? listenerList.ToList() : null;
        }
        if (listenerSnapshot is null)
        {
            return;
        }

        // 2. 按注册顺序依次异步执行监听器，异常时交由错误隔离回调或记录日志后向上抛出
        foreach (var listenerEntry in listenerSnapshot)
        {
            try
            {
                await listenerEntry.Handler(eventData);
            }
            catch (Exception exception)
            {
                if (onListenerFailure is not null)
                {
                    onListenerFailure(listenerEntry.Key, exception);
                }
                else
                {
                    Serilog.Log.Error(exception, "EventService 事件 {Event} 监听器 {Key} 执行异常", typeof(TEvent).Name, listenerEntry.Key);
                    throw;
                }
            }
        }
    }
}
