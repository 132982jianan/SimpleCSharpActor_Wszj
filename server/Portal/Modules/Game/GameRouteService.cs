using Common.Di;
using Common.Service;
using Portal.Modules.Game.Manager;
using Portal.Modules.Game.Model;

namespace Portal.Modules.Game;

/*
 功能：Portal 入口服区服路由、兼容网关地址分配与集群就绪汇总对外唯一服务入口。
 */
public sealed class GameRouteService : IService
{
    [Inject] private GameRouteManager _gameRouteManager = null!;

    /*
     功能：（客户端 HTTP -> Portal.GameRouteService）分配首个可用普通区服 Game 节点公网连接地址。
     */
    public GameAddressResponse SelectGameAddress(GameAddressRequest gameAddressRequest)
    {
        return _gameRouteManager.SelectGameAddress();
    }

    /*
     功能：（客户端 HTTP -> Portal.GameRouteService）查询全量可用普通区服列表及跨服就绪标记。
     */
    public ServerListResponse GetServerList(ServerListRequest serverListRequest)
    {
        return _gameRouteManager.GetServerList();
    }

    /*
     功能：（监控/探针 HTTP -> Portal.GameRouteService）汇总当前集群 Game、CrossGame 与 Center 节点就绪健康状态。
     */
    public HealthResponse GetHealthStatus(HealthRequest healthRequest)
    {
        return _gameRouteManager.GetHealthStatus();
    }
}
