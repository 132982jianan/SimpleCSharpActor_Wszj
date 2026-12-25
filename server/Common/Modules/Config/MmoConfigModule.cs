using cfg;
using Common.Service;

namespace Common.Modules.Config;

/// <summary>MMO 全量 Luban 策划表无锁快照模块（Volatile 原子切换，支持 Insight 一键热重载）</summary>
public sealed class MmoConfigModule : IConfigModule, IService
{
    private Tables? _tablesSnapshot;

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Config;
        }
    }

    public Tables Tables
    {
        get
        {
            return Volatile.Read(ref _tablesSnapshot) ?? throw new InvalidOperationException("MmoConfigModule 尚未加载策划表");
        }
    }

    public void OnConfigReloaded(Tables tables)
    {
        Volatile.Write(ref _tablesSnapshot, tables);
    }
}
