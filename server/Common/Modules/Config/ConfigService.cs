using Common.Di;
using Common.Modules.Rank;
using Common.Modules.Shop;
using Common.Service;

namespace Common.Modules.Config;

/*
 功能：策划配置统一注册、启动加载与运行时热重载对外唯一服务入口。
 */
public sealed class ConfigService : IService
{
    [Inject] private ConfigManager _configManager = null!;
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private ShopConfigModule _shopConfigModule = null!;
    [Inject] private RankConfigModule _rankConfigModule = null!;

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Config;
        }
    }

    /*
     功能：（节点启动生命周期 -> ConfigService）在服务初始化阶段向 ConfigManager 统一注册 MMO、全局、商城与排行榜配置模块。
     */
    public Task OnInitAsync()
    {
        _configManager.RegisterModule(_mmoConfigModule);
        _configManager.RegisterModule(_globalConfigModule);
        _configManager.RegisterModule(_shopConfigModule);
        _configManager.RegisterModule(_rankConfigModule);
        return Task.CompletedTask;
    }

    /*
     功能：（节点启动 / DaemonRpcImpl -> ConfigService）触发本节点 Luban 全量配置表加载或热重载。
     */
    public Task<string> LoadOrReloadAsync()
    {
        return _configManager.ReloadAsync();
    }
}
