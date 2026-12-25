using cfg;
using Common.Service;

namespace Common.Modules.Config;

/// <summary>全局常量配置快照模块（无锁 Volatile 读取，支持热重载原子切换）</summary>
public sealed class GlobalConfigModule : IConfigModule, IService
{
    private GlobalConfig? _snapshot;

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Config;
        }
    }

    public GlobalConfig Current
    {
        get
        {
            return Volatile.Read(ref _snapshot) ?? throw new InvalidOperationException("GlobalConfig 尚未加载");
        }
    }

    public void OnConfigReloaded(Tables tables)
    {
        Volatile.Write(ref _snapshot, tables.TbGlobalConfig.Data);
    }
}
