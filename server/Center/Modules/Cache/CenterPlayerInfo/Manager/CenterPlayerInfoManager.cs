using System.Collections.Concurrent;
using Center.Modules.Cache.CenterPlayerInfo.Model;
using Common.Db;
using Common.Di;
using Common.Mongo;
using Common.Proto;
using Common.Rpc;
using Google.Protobuf;
using MongoDB.Driver;
using Rpc;

namespace Center.Modules.Cache.CenterPlayerInfo.Manager;

/*
 功能：Center 全服玩家摘要与在线路由统一缓存管理器。
 使用单个 ConcurrentDictionary 同时维护在线路由与离线角色摘要缓存（Online 标识在线态）：
 在线角色直接命中内存实时数据；未命中缓存的离线角色自动从 MongoDB 拉取并写入字典缓存。
 */
public sealed class CenterPlayerInfoManager
{
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, CenterPlayerSummary> _players = new();

    /*
     功能：（CenterRpcImpl -> CenterPlayerInfoManager）并发登记或更新在线玩家路由与摘要（Online=true），保留既有跨服队伍绑定。
     */
    public Task<CenterPlayerOnlineAnswer> HandlePlayerOnlineAsync(CenterPlayerOnlineAsk onlineAsk)
    {
        _players.AddOrUpdate(
            onlineAsk.RoleId,
            _ => BuildOnlinePlayerInfo(onlineAsk, 0L),
            (_, existingPlayer) => BuildOnlinePlayerInfo(onlineAsk, existingPlayer.TeamId));

        return Task.FromResult(new CenterPlayerOnlineAnswer { Ok = true });
    }

    /*
     功能：（CenterRpcImpl -> CenterPlayerInfoManager）按有效非零字段增量更新在线角色的当前节点、等级、战力、地图分线与公会信息。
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
     功能：（CenterRpcImpl -> CenterPlayerInfoManager）校验来源节点匹配后将角色置为离线（Online=false），保留其最新摘要缓存供离线查询。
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
     功能：（CenterRpcImpl -> CenterPlayerInfoManager）查询指定角色当前是否在线及其所在节点、公会、队伍与基础展示信息。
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
     功能：（Center 各业务领域 -> CenterPlayerInfoManager）获取单个角色摘要信息：优先命中内存并发字典，未命中则从 MongoDB 拉取并存入字典缓存。
     */
    public async Task<CenterPlayerSummary?> GetPlayerInfoAsync(long roleId)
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
     功能：（Center 好友/公会/组队等领域 -> CenterPlayerInfoManager）批量获取多个角色摘要信息：已缓存角色直读内存，缺失角色单次批量查库并写入字典缓存。
     */
    public async Task<Dictionary<long, CenterPlayerSummary>> GetPlayerInfosAsync(IEnumerable<long> roleIds)
    {
        var resultMap = new Dictionary<long, CenterPlayerSummary>();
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
     功能：（Center 好友等领域 -> CenterPlayerInfoManager）获取同区服推荐玩家摘要列表：优先随机选取本区在线玩家，不足时从本区已缓存离线角色与 MongoDB 最近登录角色补齐。
     */
    public async Task<List<CenterPlayerSummary>> GetRecommendPlayersAsync(int sectorId, HashSet<long> excludedRoleIds, int limit)
    {
        var targetSectorId = Math.Max(1, sectorId);
        var maxCount = Math.Clamp(limit, 1, 20);
        var onlineCandidates = new List<CenterPlayerSummary>();
        var offlineCandidates = new List<CenterPlayerSummary>();

        foreach (var playerInfo in _players.Values)
        {
            if (playerInfo.RoleId <= 0L || playerInfo.SectorId != targetSectorId || excludedRoleIds.Contains(playerInfo.RoleId))
            {
                continue;
            }
            if (playerInfo.Online)
            {
                onlineCandidates.Add(playerInfo);
            }
            else
            {
                offlineCandidates.Add(playerInfo);
            }
        }

        ShuffleCandidates(onlineCandidates);
        ShuffleCandidates(offlineCandidates);

        var selectedPlayers = new List<CenterPlayerSummary>(maxCount);
        var selectedRoleIds = new HashSet<long>(excludedRoleIds);

        foreach (var onlineCandidate in onlineCandidates)
        {
            if (selectedPlayers.Count >= maxCount)
            {
                return selectedPlayers;
            }
            if (selectedRoleIds.Add(onlineCandidate.RoleId))
            {
                selectedPlayers.Add(onlineCandidate);
            }
        }

        foreach (var offlineCandidate in offlineCandidates)
        {
            if (selectedPlayers.Count >= maxCount)
            {
                return selectedPlayers;
            }
            if (selectedRoleIds.Add(offlineCandidate.RoleId))
            {
                selectedPlayers.Add(offlineCandidate);
            }
        }

        var remainCount = maxCount - selectedPlayers.Count;
        var filterDefinition = Builders<DbRole>.Filter.And(
            Builders<DbRole>.Filter.Eq(dbRole => dbRole.Deleted, false),
            Builders<DbRole>.Filter.Eq(dbRole => dbRole.SectorId, targetSectorId),
            Builders<DbRole>.Filter.Nin(dbRole => dbRole.RoleId, selectedRoleIds));
        var dbRoles = await GameDb.Global.DbRole.Raw
            .Find(filterDefinition)
            .SortByDescending(dbRole => dbRole.LastLoginAt)
            .Limit(remainCount)
            .ToListAsync();

        foreach (var dbRole in dbRoles)
        {
            var cachedPlayer = _players.GetOrAdd(dbRole.RoleId, _ => BuildOfflinePlayerInfo(dbRole));
            if (selectedRoleIds.Add(cachedPlayer.RoleId))
            {
                selectedPlayers.Add(cachedPlayer);
            }
        }

        return selectedPlayers;
    }

    /*
     功能：（Center 并发只读上下文）查询指定角色的实时在线快照（离线时返回 null）。
     */
    public CenterPlayerSummary? TryGetOnlineSnapshot(long roleId)
    {
        return _players.TryGetValue(roleId, out var playerInfo) && playerInfo.Online ? playerInfo : null;
    }

    /*
     功能：（Center 并发只读上下文）拷贝返回当前全服所有在线玩家快照列表。
     */
    public List<CenterPlayerSummary> GetAllOnlineSnapshots()
    {
        return _players.Values.Where(playerInfo => playerInfo.Online).ToList();
    }

    /*
     功能：（Center.TeamMgrActor -> CenterPlayerInfoManager）更新指定角色的跨服队伍 ID 绑定。
     */
    public void UpdateTeamBinding(long roleId, long teamId)
    {
        if (_players.TryGetValue(roleId, out var playerInfo))
        {
            playerInfo.TeamId = teamId;
        }
    }

    /*
     功能：（Center.GuildMgrActor -> CenterPlayerInfoManager）更新指定角色的公会 ID 绑定。
     */
    public void UpdateGuildBinding(long roleId, long guildId)
    {
        if (_players.TryGetValue(roleId, out var playerInfo))
        {
            playerInfo.GuildId = guildId;
        }
    }

    /*
     功能：（Center 各领域 -> CenterPlayerInfoManager -> 目标 Game）查找在线角色所在 Game 节点并异步投递定向下行推送。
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
     功能：（Center 各领域 -> CenterPlayerInfoManager -> 全部 Game）向全部在线 Game 节点广播指定区服或全服下行消息。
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
     功能：（CenterPlayerInfoManager 内部转换）从上线请求构造在线状态（Online=true）的玩家路由与摘要条目。
     */
    private static CenterPlayerSummary BuildOnlinePlayerInfo(CenterPlayerOnlineAsk onlineAsk, long teamId)
    {
        return new CenterPlayerSummary
        {
            AccountId = onlineAsk.AccountId,
            RoleId = onlineAsk.RoleId,
            SectorId = onlineAsk.SectorId,
            CurrentNodeId = onlineAsk.CurrentNodeId > 0 ? onlineAsk.CurrentNodeId : onlineAsk.SectorId,
            Name = onlineAsk.Name,
            Profession = onlineAsk.Profession,
            Level = onlineAsk.Level,
            CombatPower = onlineAsk.CombatPower,
            MapId = onlineAsk.MapId,
            LineId = onlineAsk.LineId,
            GuildId = onlineAsk.GuildId,
            TeamId = teamId,
            Online = true
        };
    }

    /*
     功能：（CenterPlayerInfoManager 内部工具）使用 Fisher-Yates 原地洗牌，保证每次换一批推荐顺序有变化。
     */
    private static void ShuffleCandidates(List<CenterPlayerSummary> candidates)
    {
        for (var index = candidates.Count - 1; index > 0; index--)
        {
            var swapIndex = Random.Shared.Next(index + 1);
            (candidates[index], candidates[swapIndex]) = (candidates[swapIndex], candidates[index]);
        }
    }

    /*
     功能：（CenterPlayerInfoManager 内部转换）从角色持久化文档构造离线状态（Online=false）的玩家摘要缓存条目。
     */
    private static CenterPlayerSummary BuildOfflinePlayerInfo(DbRole dbRole)
    {
        return new CenterPlayerSummary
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
