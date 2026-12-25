namespace Common.Service;

/// <summary>服务三阶段初始化排序优先级（数值越小越早初始化，停服时严格逆序关闭）</summary>
public enum ServiceOrder
{
    Config = 10,
    Event = 20,
    Core = 30,
    Default = 100
}

/// <summary>领域服务统一生命周期接口</summary>
public interface IService
{
    ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Default;
        }
    }

    /// <summary>阶段一：在基础设施连接前初始化（注册事件监听、校验路由表等）</summary>
    Task OnInitAsync()
    {
        return Task.CompletedTask;
    }

    /// <summary>阶段二：在 Nacos/Mongo/Redis 就绪后执行（绑定 Actor 处理器、启动后台定时任务）</summary>
    Task OnAfterInitAsync()
    {
        return Task.CompletedTask;
    }

    /// <summary>阶段三：优雅停服时按逆序执行（排空 Actor、释放资源）</summary>
    Task OnShutdownAsync()
    {
        return Task.CompletedTask;
    }
}
