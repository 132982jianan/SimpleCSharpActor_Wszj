using System.Collections.Concurrent;
using Center.Modules.Player.Model;
using Common.Db;
using Common.Di;
using Common.Mongo;
using Common.Proto;
using Common.Rpc;
using Google.Protobuf;
using MongoDB.Driver;
using Rpc;

namespace Center.Modules.Player.Manager;

/*
 功能：Center 全服玩家在线路由与摘要统一缓存管理器。
 使用单个 ConcurrentDictionary 同时维护在线路由与离线角色摘要缓存（Online 标识在线态）：
 在线角色直接命中内存实时数据；未命中缓存的离线角色自动从 MongoDB 拉取并写入字典缓存。
 */
public sealed class CenterPlayerMgrManager
{
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, CenterPlayerInfo> _players = new();

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrManager）并发登记或更新在线玩家路由与摘要（Online=true），保留既有跨服队伍绑定。
     */
    public Task<CenterPlayerOnlineAnswer> HandlePlayerOnlineAsync(CenterPlayerOnlineAsk onlineAsk)
    {
        var currentNodeId = onlineAsk.CurrentNodeId > 0 ? onlineAsk.CurrentNodeId : onlineAsk.SectorId;
        _players.AddOrUpdate(
            onlineAsk.RoleId,
            _ => new CenterPlayerInfo
            {
                AccountId = onlineAsk.AccountId,
                RoleId = onlineAsk.RoleId,
                SectorId = onlineAsk.SectorId,
                CurrentNodeId = currentNodeId,
                Name = onlineAsk.Name,
                Profession = onlineAsk.Profession,
                Level = onlineAsk.Level,
                CombatPower = onlineAsk.CombatPower,
                MapId = onlineAsk.MapId,
                LineId = onlineAsk.LineId,
                GuildId = onlineAsk.GuildId,
                Online = true
            },
            (_, existingPlayer) => new CenterPlayerInfo
            {
                AccountId = onlineAsk.AccountId,
                RoleId = onlineAsk.RoleId,
                SectorId = onlineAsk.SectorId,
                CurrentNodeId = currentNodeId,
                Name = onlineAsk.Name,
                Profession = onlineAsk.Profession,
                Level = onlineAsk.Level,
                CombatPower = onlineAsk.CombatPower,
                MapId = onlineAsk.MapId,
                LineId = onlineAsk.LineId,
                GuildId = onlineAsk.GuildId,
                TeamId = existingPlayer.TeamId,
                Online = true
            });

        return Task.FromResult(new CenterPlayerOnlineAnswer { Ok = true });
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrManager）按有效非零字段增量更新在线角色的当前节点、等级、战力、地图分线与公会信息。
     */
    public Task<CenterPlayerUpdateAnswer> HandlePlayerUpdateAsync(CenterPlayerUpdateAsk updateAsk)
    {
        if (_players.TryGetValue(updateAsk.RoleId, out var playerInfo))
        {
            if (updateAsk.CurrentNodeId > 0)
            {
                playerInfo.CurrentNodeId = updateAsk.CurrentNodeId;
            }
            if (updateAsk.Level > 0)
            {
                playerInfo.Level = updateAsk.Level;
            }
            if (updateAsk.CombatPower > 0)
            {
                playerInfo.CombatPower = updateAsk.CombatPower;
            }
            if (updateAsk.MapId > 0)
            {
                playerInfo.MapId = updateAsk.MapId;
            }
            if (updateAsk.LineId > 0)
            {
                playerInfo.LineId = updateAsk.LineId;
            }
            if (updateAsk.GuildId >= 0)
            {
                playerInfo.GuildId = updateAsk.GuildId;
            }
        }

        return Task.FromResult(new CenterPlayerUpdateAnswer { Ok = true });
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrManager）校验来源节点匹配后将角色置为离线（Online=false），保留其最新摘要缓存供离线查询。
     */
    public Task<CenterPlayerOfflineAnswer> HandlePlayerOfflineAsync(CenterPlayerOfflineAsk offlineAsk)
    {
        if (_players.TryGetValue(offlineAsk.RoleId, out var playerInfo)
            && playerInfo.Online
            && (offlineAsk.FromNodeId <= 0 || playerInfo.CurrentNodeId == offlineAsk.FromNodeId))
        {
            playerInfo.Online = false;
            playerInfo.CurrentNodeId = 0;
        }

        return Task.FromResult(new CenterPlayerOfflineAnswer { Ok = true });
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerMgrManager）查询指定角色当前是否在线及其所在节点、公会、队伍与基础展示信息。
     */
    public Task<CenterQueryOnlineRoleAnswer> HandleQueryOnlineAsync(CenterQueryOnlineRoleAsk queryAsk)
    {
        if (!_players.TryGetValue(queryAsk.RoleId, out var playerInfo) || !playerInfo.Online)
        {
            return Task.FromResult(new CenterQueryOnlineRoleAnswer { Online = false });
        }

        return Task.FromResult(new CenterQueryOnlineRoleAnswer
        {
            Online = true,
            SectorId = playerInfo.SectorId,
            CurrentNodeId = playerInfo.CurrentNodeId,
            Name = playerInfo.Name,
            Profession = playerInfo.Profession,
            Level = playerInfo.Level,
            CombatPower = playerInfo.CombatPower,
            GuildId = playerInfo.GuildId,
            TeamId = playerInfo.TeamId
        });
    }

    /*
     功能：（Center 各业务领域 -> CenterPlayerMgrManager）获取单个角色摘要信息：优先命中内存并发字典，未命中则从 MongoDB 拉取并存入字典缓存。
     */
    public async Task<CenterPlayerInfo?> GetPlayerInfoAsync(long roleId)
    {
        if (roleId <= 0L)
        {
            return null;
        }

        if (_players.TryGetValue(roleId, out var cachedPlayer))
        {
            return cachedPlayer;
        }

        var dbRole = await GameDb.Global.DbRole.FindByIdAsync(roleId);
        if (dbRole is null || dbRole.Deleted)
        {
            return null;
        }

        var loadedPlayer = BuildOfflinePlayerInfo(dbRole);
        return _players.GetOrAdd(roleId, loadedPlayer);
    }

    /*
     功能：（Center 好友/公会/组队等领域 -> CenterPlayerMgrManager）批量获取多个角色摘要信息：已缓存角色直读内存，缺失角色单次批量查库并写入字典缓存。
     */
    public async Task<Dictionary<long, CenterPlayerInfo>> GetPlayerInfosAsync(IEnumerable<long> roleIds)
    {
        var resultMap = new Dictionary<long, CenterPlayerInfo>();
        var missingRoleIds = new HashSet<long>();

        foreach (var roleId in roleIds)
        {
            if (roleId <= 0L || resultMap.ContainsKey(roleId))
            {
                continue;
            }

            if (_players.TryGetValue(roleId, out var cachedPlayer))
            {
                resultMap[roleId] = cachedPlayer;
            }
            else
            {
                missingRoleIds.Add(roleId);
            }
        }

        if (missingRoleIds.Count == 0)
        {
            return resultMap;
        }

        var filterDefinition = Builders<DbRole>.Filter.And(
            Builders<DbRole>.Filter.In(dbRole => dbRole.RoleId, missingRoleIds),
            Builders<DbRole>.Filter.Eq(dbRole => dbRole.Deleted, false));
        var loadedRoles = await GameDb.Global.DbRole.Raw.Find(filterDefinition).ToListAsync();
        foreach (var dbRole in loadedRoles)
        {
            var playerInfo = _players.GetOrAdd(dbRole.RoleId, _ => BuildOfflinePlayerInfo(dbRole));
            resultMap[dbRole.RoleId] = playerInfo;
        }

        return resultMap;
    }

    /*
     功能：（Center 并发只读上下文）查询指定角色的实时在线快照（离线时返回 null）。
     */
    public CenterPlayerInfo? TryGetOnlineSnapshot(long roleId)
    {
        return _players.TryGetValue(roleId, out var playerInfo) && playerInfo.Online ? playerInfo : null;
    }

    /*
     功能：（Center 并发只读上下文）拷贝返回当前全服所有在线玩家快照列表。
     */
    public List<CenterPlayerInfo> GetAllOnlineSnapshots()
    {
        return _players.Values.Where(playerInfo => playerInfo.Online).ToList();
    }

    /*
     功能：（Center.TeamMgrActor -> CenterPlayerMgrManager）更新指定角色的跨服队伍 ID 绑定。
     */
    public void UpdateTeamBinding(long roleId, long teamId)
    {
        if (_players.TryGetValue(roleId, out var playerInfo))
        {
            playerInfo.TeamId = teamId;
        }
    }

    /*
     功能：（Center.GuildMgrActor -> CenterPlayerMgrManager）更新指定角色的公会 ID 绑定。
     */
    public void UpdateGuildBinding(long roleId, long guildId)
    {
        if (_players.TryGetValue(roleId, out var playerInfo))
        {
            playerInfo.GuildId = guildId;
        }
    }

    /*
     功能：（Center 各领域 -> CenterPlayerMgrManager -> 目标 Game）查找在线角色所在 Game 节点并异步投递定向下行推送。
     */
    public void PushToRole(long roleId, IMessage pushMessage)
    {
        if (!_players.TryGetValue(roleId, out var playerInfo) || !playerInfo.Online || playerInfo.CurrentNodeId <= 0)
        {
            return;
        }

        var msgId = (int)ClientMessageRegistry.ResolveMsgId(pushMessage);
        var bodyBytes = ByteString.CopyFrom(pushMessage.ToByteArray());
        var targetNodeId = playerInfo.CurrentNodeId;
        _cluster.PostGame(targetNodeId, (gameRpcClient, callOptions) =>
            gameRpcClient.PushToPlayerAsync(new GamePushToPlayerAsk
            {
                RoleId = roleId,
                MsgId = msgId,
                Body = bodyBytes
            }, callOptions));
    }

    /*
     功能：（Center 各领域 -> CenterPlayerMgrManager -> 全部 Game）向全部在线 Game 节点广播指定区服或全服下行消息。
     */
    public void BroadcastOnline(int sectorId, IMessage pushMessage)
    {
        var msgId = (int)ClientMessageRegistry.ResolveMsgId(pushMessage);
        var bodyBytes = ByteString.CopyFrom(pushMessage.ToByteArray());

        _cluster.PostAllGame((gameRpcClient, callOptions) =>
            gameRpcClient.BroadcastOnlineAsync(new GameBroadcastOnlineAsk
            {
                SectorId = sectorId,
                MsgId = msgId,
                Body = bodyBytes
            }, callOptions));
    }

    /*
     功能：（CenterPlayerMgrManager 内部转换）从角色持久化文档构造离线状态（Online=false）的玩家摘要缓存条目。
     */
    private static CenterPlayerInfo BuildOfflinePlayerInfo(DbRole dbRole)
    {
        return new CenterPlayerInfo
        {
            AccountId = dbRole.AccountId,
            RoleId = dbRole.RoleId,
            SectorId = dbRole.SectorId,
            CurrentNodeId = 0,
            Name = dbRole.Name,
            Profession = dbRole.Profession,
            Level = dbRole.Level,
            CombatPower = dbRole.CombatPower,
            MapId = dbRole.MapId,
            GuildId = dbRole.GuildId,
            Online = false
        };
    }
}
