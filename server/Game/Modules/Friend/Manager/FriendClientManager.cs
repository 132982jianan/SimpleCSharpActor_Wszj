using Common.Di;
using Common.Rpc;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Friend.Manager;

/*
 功能：Game 侧好友管理器，零直连数据库，统一通过 Center.FriendMgrActor 完成好友列表查询与关系操作。
 */
public sealed class FriendClientManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.FriendMgrActor）向 Center 查询角色好友、申请与黑名单列表并下发客户端。
     */
    public async Task HandleFriendListAsync(PlayerActor playerActor, FriendListReq friendListReq)
    {
        // 1. 向 Center.FriendMgrActor 发起好友列表查询 RPC
        var playerState = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.FriendListAsync(new CenterFriendListAsk
            {
                RoleId = playerState.DbRole.RoleId,
                SectorId = playerState.DbRole.SectorId,
                Req = friendListReq
            }, callOptions));

        // 2. 将查询结果或降级错误码推送给玩家
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new FriendListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.FriendMgrActor）携带角色基础快照调用 Center 执行好友关系变更操作。
     */
    public async Task HandleFriendActionAsync(PlayerActor playerActor, FriendActionReq friendActionReq)
    {
        // 1. 提取角色实时快照并向 Center.FriendMgrActor 发起好友操作 RPC
        var playerState = playerActor.MustState();
        var dbRole = playerState.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.FriendActionAsync(new CenterFriendActionAsk
            {
                RoleId = dbRole.RoleId,
                SectorId = dbRole.SectorId,
                RoleName = dbRole.Name,
                Profession = dbRole.Profession,
                Level = dbRole.Level,
                CombatPower = dbRole.CombatPower,
                Req = friendActionReq
            }, callOptions));

        // 2. 下发好友操作回执给客户端
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new FriendActionResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }
}
