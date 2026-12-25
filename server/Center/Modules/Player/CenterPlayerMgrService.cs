using Center.Modules.Player.Manager;
using Center.Modules.Player.Model;
using Common.Di;
using Common.Service;
using Google.Protobuf;
using Rpc;

namespace Center.Modules.Player;

/*
 功能：Center 玩家路由与摘要缓存对外唯一服务入口，基于 ConcurrentDictionary 统一维护在线路由与离线摘要缓存。
 */
public sealed class CenterPlayerMgrService : IService
{
    [Inject] private CenterPlayerMgrManager _playerMgrManager = null!;

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrService）受理玩家上线路由注册请求。
     */
    public Task<CenterPlayerOnlineAnswer> PlayerOnlineAsync(CenterPlayerOnlineAsk onlineAsk)
    {
        return _playerMgrManager.HandlePlayerOnlineAsync(onlineAsk);
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrService）受理玩家在线状态增量更新请求。
     */
    public Task<CenterPlayerUpdateAnswer> PlayerUpdateAsync(CenterPlayerUpdateAsk updateAsk)
    {
        return _playerMgrManager.HandlePlayerUpdateAsync(updateAsk);
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrService）受理玩家下线路由注销请求（保留摘要缓存并置 Online=false）。
     */
    public Task<CenterPlayerOfflineAnswer> PlayerOfflineAsync(CenterPlayerOfflineAsk offlineAsk)
    {
        return _playerMgrManager.HandlePlayerOfflineAsync(offlineAsk);
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrService）受理在线角色路由查询请求。
     */
    public Task<CenterQueryOnlineRoleAnswer> QueryOnlineRoleAsync(CenterQueryOnlineRoleAsk queryAsk)
    {
        return _playerMgrManager.HandleQueryOnlineAsync(queryAsk);
    }

    /*
     功能：（Center 各业务领域 -> CenterPlayerMgrService）获取单个玩家摘要信息（命中内存直返，未命中查库并存入并发字典缓存）。
     */
    public Task<CenterPlayerInfo?> GetPlayerInfoAsync(long roleId)
    {
        return _playerMgrManager.GetPlayerInfoAsync(roleId);
    }

    /*
     功能：（Center 好友/公会/组队等领域 -> CenterPlayerMgrService）批量获取多个玩家摘要信息（命中直返，缺失批量查库并缓存）。
     */
    public Task<Dictionary<long, CenterPlayerInfo>> GetPlayerInfosAsync(IEnumerable<long> roleIds)
    {
        return _playerMgrManager.GetPlayerInfosAsync(roleIds);
    }

    /*
     功能：（Center 各领域并发只读上下文）查询指定角色的实时在线快照（离线返回 null）。
     */
    public CenterPlayerInfo? TryGetOnlineSnapshot(long roleId)
    {
        return _playerMgrManager.TryGetOnlineSnapshot(roleId);
    }

    /*
     功能：（Center 各领域并发只读上下文）获取当前全服所有在线玩家快照列表，用于频道筛选与在线指标统计。
     */
    public List<CenterPlayerInfo> GetAllOnlineSnapshots()
    {
        return _playerMgrManager.GetAllOnlineSnapshots();
    }

    /*
     功能：（Center.TeamMgrActor -> CenterPlayerMgrService）同步更新角色缓存中的队伍 ID 绑定。
     */
    public void UpdateTeamBinding(long roleId, long teamId)
    {
        _playerMgrManager.UpdateTeamBinding(roleId, teamId);
    }

    /*
     功能：（Center.GuildMgrActor -> CenterPlayerMgrService）同步更新角色缓存中的公会 ID 绑定。
     */
    public void UpdateGuildBinding(long roleId, long guildId)
    {
        _playerMgrManager.UpdateGuildBinding(roleId, guildId);
    }

    /*
     功能：（Center 各领域 -> CenterPlayerMgrService -> 目标 Game）按在线路由定位角色所在 Game 节点并定向推送下行消息。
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
