using Center.Modules.Player.Actor;
using Center.Modules.Player.Manager;
using Center.Modules.Player.Model;
using Common.Actor;
using Common.Di;
using Common.Service;
using Google.Protobuf;
using Rpc;

namespace Center.Modules.Player;

/*
功能：Center 在线玩家路由索引对外唯一服务入口，负责向 CenterPlayerMgrActor 投递路由消息、承接邮箱回调并提供并发快照与跨节点推送能力。
*/
public sealed class CenterPlayerMgrService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CenterPlayerMgrManager _playerMgrManager = null!;

    /*
    功能：（CenterRpcImpl -> Center.CenterPlayerMgrActor）向 CenterPlayerMgrActor 发起玩家上线路由注册 CallProtoAsync 请求。
    */
    public async Task<CenterPlayerOnlineAnswer> PlayerOnlineAsync(CenterPlayerOnlineAsk onlineAsk)
    {
        // 1. 投递玩家上线路由消息至 CenterPlayerMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CenterPlayerMgrActorId, CenterPlayerMgrActorState, CenterPlayerOnlineAsk, CenterPlayerOnlineAnswer>(
            CenterPlayerMgrActorId.Instance,
            onlineAsk);

        // 2. 兜底返回失败应答或注册结果
        return answer ?? new CenterPlayerOnlineAnswer { Ok = false };
    }

    /*
    功能：（CenterRpcImpl -> Center.CenterPlayerMgrActor）向 CenterPlayerMgrActor 发起玩家在线状态更新 CallProtoAsync 请求。
    */
    public async Task<CenterPlayerUpdateAnswer> PlayerUpdateAsync(CenterPlayerUpdateAsk updateAsk)
    {
        // 1. 投递玩家状态增量更新消息至 CenterPlayerMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CenterPlayerMgrActorId, CenterPlayerMgrActorState, CenterPlayerUpdateAsk, CenterPlayerUpdateAnswer>(
            CenterPlayerMgrActorId.Instance,
            updateAsk);

        // 2. 兜底返回失败应答或更新结果
        return answer ?? new CenterPlayerUpdateAnswer { Ok = false };
    }

    /*
    功能：（CenterRpcImpl -> Center.CenterPlayerMgrActor）向 CenterPlayerMgrActor 发起玩家下线路由注销 CallProtoAsync 请求。
    */
    public async Task<CenterPlayerOfflineAnswer> PlayerOfflineAsync(CenterPlayerOfflineAsk offlineAsk)
    {
        // 1. 投递玩家下线注销消息至 CenterPlayerMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CenterPlayerMgrActorId, CenterPlayerMgrActorState, CenterPlayerOfflineAsk, CenterPlayerOfflineAnswer>(
            CenterPlayerMgrActorId.Instance,
            offlineAsk);

        // 2. 兜底返回失败应答或注销结果
        return answer ?? new CenterPlayerOfflineAnswer { Ok = false };
    }

    /*
    功能：（CenterRpcImpl -> Center.CenterPlayerMgrActor）向 CenterPlayerMgrActor 发起在线角色路由查询 CallProtoAsync 请求。
    */
    public async Task<CenterQueryOnlineRoleAnswer> QueryOnlineRoleAsync(CenterQueryOnlineRoleAsk queryAsk)
    {
        // 1. 投递在线角色查询消息至 CenterPlayerMgrActor 邮箱
        var answer = await _actorManager.CallProtoAsync<CenterPlayerMgrActorId, CenterPlayerMgrActorState, CenterQueryOnlineRoleAsk, CenterQueryOnlineRoleAnswer>(
            CenterPlayerMgrActorId.Instance,
            queryAsk);

        // 2. 兜底返回离线应答或在线路由详情
        return answer ?? new CenterQueryOnlineRoleAnswer { Online = false };
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）受理玩家上线消息，委托 CenterPlayerMgrManager 串行登记在线路由与快照。
    */
    public Task<CenterPlayerOnlineAnswer> HandlePlayerOnlineAsync(CenterPlayerMgrActor actor, CenterPlayerOnlineAsk onlineAsk)
    {
        return _playerMgrManager.HandlePlayerOnlineAsync(actor, onlineAsk);
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）受理玩家在线状态更新消息，委托 CenterPlayerMgrManager 增量刷新节点与属性字段。
    */
    public Task<CenterPlayerUpdateAnswer> HandlePlayerUpdateAsync(CenterPlayerMgrActor actor, CenterPlayerUpdateAsk updateAsk)
    {
        return _playerMgrManager.HandlePlayerUpdateAsync(actor, updateAsk);
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）受理玩家下线消息，委托 CenterPlayerMgrManager 按来源节点校验并清理在线路由。
    */
    public Task<CenterPlayerOfflineAnswer> HandlePlayerOfflineAsync(CenterPlayerMgrActor actor, CenterPlayerOfflineAsk offlineAsk)
    {
        return _playerMgrManager.HandlePlayerOfflineAsync(actor, offlineAsk);
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）受理在线角色查询消息，委托 CenterPlayerMgrManager 返回角色在线态与路由属性。
    */
    public Task<CenterQueryOnlineRoleAnswer> HandleQueryOnlineAsync(CenterPlayerMgrActor actor, CenterQueryOnlineRoleAsk queryAsk)
    {
        return _playerMgrManager.HandleQueryOnlineAsync(actor, queryAsk);
    }

    /*
    功能：（Center 各领域并发只读上下文）查询指定角色的并发在线快照，供跨领域读路径直接访问。
    */
    public CenterOnlinePlayer? TryGetOnlineSnapshot(long roleId)
    {
        return _playerMgrManager.TryGetOnlineSnapshot(roleId);
    }

    /*
    功能：（Center 各领域并发只读上下文）获取当前全服所有在线玩家快照列表，用于频道筛选与在线指标统计。
    */
    public List<CenterOnlinePlayer> GetAllOnlineSnapshots()
    {
        return _playerMgrManager.GetAllOnlineSnapshots();
    }

    /*
    功能：（Center.TeamMgrActor -> CenterPlayerMgrService）同步更新在线角色快照中的队伍 ID 绑定。
    */
    public void UpdateTeamBinding(long roleId, long teamId)
    {
        _playerMgrManager.UpdateTeamBinding(roleId, teamId);
    }

    /*
    功能：（Center.GuildMgrActor -> CenterPlayerMgrService）同步更新在线角色快照中的公会 ID 绑定。
    */
    public void UpdateGuildBinding(long roleId, long guildId)
    {
        _playerMgrManager.UpdateGuildBinding(roleId, guildId);
    }

    /*
    功能：（Center 各领域 -> CenterPlayerMgrService -> 目标 Game）按在线快照定位角色所在 Game 节点并定向推送下行消息。
    */
    public void PushToRole(long roleId, IMessage pushMessage)
    {
        _playerMgrManager.PushToRole(roleId, pushMessage);
    }

    /*
    功能：（Center 各领域 -> CenterPlayerMgrService -> 全部 Game）向全部在线 Game 节点广播全服或指定区服下行推送消息。
    */
    public void BroadcastOnline(int sectorId, IMessage pushMessage)
    {
        _playerMgrManager.BroadcastOnline(sectorId, pushMessage);
    }
}
