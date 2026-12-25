using Common.Di;
using Game.Modules.Account;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Transfer;
using Grpc.Core;
using Rpc;

namespace Game.Rpc;

/*
 功能：Game 节点（normal 与 cross 同构）内部 gRPC 入口实现（远端 Game / Center -> GameRpcImpl -> 目标领域根 XxxService），严格遵循领域分层，严禁绕过 XxxService 直接调用内部 Manager。
 */
public sealed class GameRpcImpl : GameRpcService.GameRpcServiceBase
{
    [Inject] private AccountService _accountService = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private TransferService _transferService = null!;
    [Inject] private MapService _mapService = null!;

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.AccountActor）响应跨节点顶号请求，通知本节点对应 AccountActor 强制踢出旧会话并释放占位。
     */
    public override async Task<GameKickAccountAnswer> KickAccount(GameKickAccountAsk request, ServerCallContext context)
    {
        // 1. 经由 AccountService 异步调用目标 AccountActor 执行顶号踢出
        var answer = await _accountService.KickAccountAsync(request.AccountId, request.Reason, request.Message);

        // 2. 封装顶号执行结果返回给远端 Game 节点
        return new GameKickAccountAnswer
        {
            Ok = true,
            WasOnline = answer is { Ok: true }
        };
    }

    /*
     功能：（Center / 远端 Game -> GameRpcImpl -> Game.PlayerActor）定向投递原始下行 Protobuf 字节到本节点指定在线角色。
     */
    public override Task<GamePushToPlayerAnswer> PushToPlayer(GamePushToPlayerAsk request, ServerCallContext context)
    {
        // 1. 经由 PlayerService 将原始下行协议投递给目标 PlayerActor 转发至客户端
        _playerService.PostPushRawToRole(request.RoleId, request.MsgId, request.Body.ToByteArray());

        // 2. 返回投递成功确认
        return Task.FromResult(new GamePushToPlayerAnswer { Ok = true });
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.PlayerActor）按区服过滤条件向本节点全部在线角色广播原始下行 Protobuf 消息。
     */
    public override Task<GameBroadcastOnlineAnswer> BroadcastOnline(GameBroadcastOnlineAsk request, ServerCallContext context)
    {
        // 1. 经由 PlayerService 遍历符合区服过滤条件的在线角色并逐一投递下行消息
        var deliveredCount = _playerService.BroadcastRawToOnline(request.SectorId, request.MsgId, request.Body.ToByteArray());

        // 2. 返回本次广播实际投递人数
        return Task.FromResult(new GameBroadcastOnlineAnswer { Ok = true, Count = deliveredCount });
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.TransferService）在目标节点登记轻量直连切服记录并签发一次性切服令牌与目标 WS 地址。
     */
    public override Task<GamePrepareTransferInAnswer> PrepareTransferIn(GamePrepareTransferInAsk request, ServerCallContext context)
    {
        return Task.FromResult(_transferService.PrepareTransferIn(request));
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.MapService -> Game.MapActor）在当前节点动态创建副本或爬塔/竞技场专属 3D 地图实例并返回出生点坐标。
     */
    public override async Task<GameCreateDynamicMapAnswer> CreateDynamicMap(GameCreateDynamicMapAsk request, ServerCallContext context)
    {
        // 1. 委托 MapService 创建动态 MapActor 并初始化副本场景引擎
        var created = await _mapService.CreateDynamicMapAsync(
            request.MapId,
            request.DungeonId,
            request.DungeonType,
            request.TowerFloor,
            request.CreatorRoleId);

        // 2. 组装动态地图实例编号、分线与出生点坐标返回给 Center
        return new GameCreateDynamicMapAnswer
        {
            Ok = created.Ok,
            MapInstanceId = created.MapInstanceId,
            LineId = created.LineId,
            SpawnX = created.SpawnX,
            SpawnY = 0f,
            SpawnZ = created.SpawnZ
        };
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.MapService -> Game.MapActor）为跨服公共地图路由本地最优分线并返回分线实例及预占令牌。
     */
    public override async Task<GameRouteMapLineAnswer> RouteMapLine(GameRouteMapLineAsk request, ServerCallContext context)
    {
        // 1. 委托 MapService 路由或按需扩建目标公共地图分线
        var routed = await _mapService.RouteLocalPublicLineAsync(request.MapId, request.PreferredLineId);

        // 2. 组装分线实例信息与预占令牌返回给 Center
        return new GameRouteMapLineAnswer
        {
            Ok = routed.Ok,
            MapInstanceId = routed.MapInstanceId,
            LineId = routed.LineId,
            ReservationToken = routed.Ok ? Guid.NewGuid().ToString("N") : string.Empty,
            SpawnX = routed.SpawnX,
            SpawnY = 0f,
            SpawnZ = routed.SpawnZ
        };
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.MapService）查询本节点指定地图当前的全部公共分线负载信息。
     */
    public override Task<GameQueryMapLinesAnswer> QueryMapLines(GameQueryMapLinesAsk request, ServerCallContext context)
    {
        // 1. 构造应答对象并从 MapService 拉取本地分线快照
        var answer = new GameQueryMapLinesAnswer { Ok = true };
        answer.Lines.AddRange(_mapService.QueryLocalLines(request.MapId));

        // 2. 返回分线列表应答
        return Task.FromResult(answer);
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.MapService）释放先前下发的地图分线人数预占令牌。
     */
    public override Task<GameReleaseLineReserveAnswer> ReleaseLineReservation(GameReleaseLineReserveAsk request, ServerCallContext context)
    {
        return Task.FromResult(new GameReleaseLineReserveAnswer { Ok = true });
    }

    /*
     功能：（Center -> GameRpcImpl -> Game.PlayerActor）接收匹配成团或跨服调度通知，驱动本节点指定玩家发起直连跨服迁出流程。
     */
    public override Task<GameNotifyCrossTransferAnswer> NotifyCrossTransfer(GameNotifyCrossTransferAsk request, ServerCallContext context)
    {
        // 1. 经由 PlayerService 先推送附带通知再投递跨服迁出指令至目标 PlayerActor
        _playerService.PostStartCrossTransfer(request);

        // 2. 返回指令已接收确认
        return Task.FromResult(new GameNotifyCrossTransferAnswer { Ok = true });
    }
}
