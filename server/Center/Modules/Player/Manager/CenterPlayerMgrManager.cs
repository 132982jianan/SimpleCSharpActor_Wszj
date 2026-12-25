using System.Collections.Concurrent;
using Center.Modules.Player.Actor;
using Center.Modules.Player.Model;
using Common.Di;
using Common.Proto;
using Common.Rpc;
using Google.Protobuf;
using Rpc;

namespace Center.Modules.Player.Manager;

/*
功能：Center 在线玩家路由索引与跨节点定向推送管理器，同时维护 Actor 串行主表与线程安全读快照。
*/
public sealed class CenterPlayerMgrManager
{
    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<long, CenterOnlinePlayer> _onlineSnapshot = new();

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）登记或覆盖玩家在线路由记录，保留既有跨服队伍绑定并同步刷新并发快照。
    */
    public Task<CenterPlayerOnlineAnswer> HandlePlayerOnlineAsync(CenterPlayerMgrActor actor, CenterPlayerOnlineAsk onlineAsk)
    {
        // 1. 获取在线路由 Actor 状态并构造最新在线玩家记录
        var state = actor.StateOrInsert(() => new CenterPlayerMgrActorState());
        var onlinePlayer = new CenterOnlinePlayer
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
            GuildId = onlineAsk.GuildId
        };

        // 2. 若角色此前已存在在线记录（如切服重登），继承既有队伍绑定
        if (state.OnlinePlayers.TryGetValue(onlineAsk.RoleId, out var existingPlayer))
        {
            onlinePlayer.TeamId = existingPlayer.TeamId;
        }

        // 3. 更新 Actor 主表与并发快照并返回成功应答
        state.OnlinePlayers[onlineAsk.RoleId] = onlinePlayer;
        _onlineSnapshot[onlineAsk.RoleId] = onlinePlayer;
        return Task.FromResult(new CenterPlayerOnlineAnswer { Ok = true });
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）按有效非零字段增量更新在线角色的当前节点、等级、战力、地图分线与公会信息。
    */
    public Task<CenterPlayerUpdateAnswer> HandlePlayerUpdateAsync(CenterPlayerMgrActor actor, CenterPlayerUpdateAsk updateAsk)
    {
        // 1. 获取在线路由 Actor 状态并查找目标角色在线记录
        var state = actor.StateOrInsert(() => new CenterPlayerMgrActorState());
        if (state.OnlinePlayers.TryGetValue(updateAsk.RoleId, out var onlinePlayer))
        {
            // 2. 逐项按需更新有效字段并同步刷新并发快照
            if (updateAsk.CurrentNodeId > 0)
            {
                onlinePlayer.CurrentNodeId = updateAsk.CurrentNodeId;
            }
            if (updateAsk.Level > 0)
            {
                onlinePlayer.Level = updateAsk.Level;
            }
            if (updateAsk.CombatPower > 0)
            {
                onlinePlayer.CombatPower = updateAsk.CombatPower;
            }
            if (updateAsk.MapId > 0)
            {
                onlinePlayer.MapId = updateAsk.MapId;
            }
            if (updateAsk.LineId > 0)
            {
                onlinePlayer.LineId = updateAsk.LineId;
            }
            if (updateAsk.GuildId >= 0)
            {
                onlinePlayer.GuildId = updateAsk.GuildId;
            }
            _onlineSnapshot[updateAsk.RoleId] = onlinePlayer;
        }

        // 3. 返回确认应答
        return Task.FromResult(new CenterPlayerUpdateAnswer { Ok = true });
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）校验来源节点匹配后清理玩家在线路由与并发快照，防止切服乱序误删。
    */
    public Task<CenterPlayerOfflineAnswer> HandlePlayerOfflineAsync(CenterPlayerMgrActor actor, CenterPlayerOfflineAsk offlineAsk)
    {
        // 1. 获取在线路由 Actor 状态并检查角色当前在线记录
        var state = actor.StateOrInsert(() => new CenterPlayerMgrActorState());
        if (state.OnlinePlayers.TryGetValue(offlineAsk.RoleId, out var onlinePlayer))
        {
            // 2. 仅当未指定来源节点或来源节点与当前所在节点一致时执行清理，避免旧节点延迟下线覆盖新节点路由
            if (offlineAsk.FromNodeId <= 0 || onlinePlayer.CurrentNodeId == offlineAsk.FromNodeId)
            {
                state.OnlinePlayers.Remove(offlineAsk.RoleId);
                _onlineSnapshot.TryRemove(offlineAsk.RoleId, out _);
            }
        }

        // 3. 返回下线确认应答
        return Task.FromResult(new CenterPlayerOfflineAnswer { Ok = true });
    }

    /*
    功能：（Center.CenterPlayerMgrActor 邮箱内）查询指定角色当前是否在线及其所在节点、公会、队伍与基础展示信息。
    */
    public Task<CenterQueryOnlineRoleAnswer> HandleQueryOnlineAsync(CenterPlayerMgrActor actor, CenterQueryOnlineRoleAsk queryAsk)
    {
        // 1. 获取在线路由 Actor 状态并尝试读取目标角色记录
        var state = actor.StateOrInsert(() => new CenterPlayerMgrActorState());
        if (!state.OnlinePlayers.TryGetValue(queryAsk.RoleId, out var onlinePlayer))
        {
            return Task.FromResult(new CenterQueryOnlineRoleAnswer { Online = false });
        }

        // 2. 组装在线角色路由与属性信息返回
        return Task.FromResult(new CenterQueryOnlineRoleAnswer
        {
            Online = true,
            SectorId = onlinePlayer.SectorId,
            CurrentNodeId = onlinePlayer.CurrentNodeId,
            Name = onlinePlayer.Name,
            Profession = onlinePlayer.Profession,
            Level = onlinePlayer.Level,
            CombatPower = onlinePlayer.CombatPower,
            GuildId = onlinePlayer.GuildId,
            TeamId = onlinePlayer.TeamId
        });
    }

    /*
    功能：（Center 并发只读上下文）从线程安全在线快照字典中读取指定角色的在线信息。
    */
    public CenterOnlinePlayer? TryGetOnlineSnapshot(long roleId)
    {
        return _onlineSnapshot.TryGetValue(roleId, out var onlinePlayer) ? onlinePlayer : null;
    }

    /*
    功能：（Center 并发只读上下文）拷贝返回当前全服在线玩家快照列表。
    */
    public List<CenterOnlinePlayer> GetAllOnlineSnapshots()
    {
        return _onlineSnapshot.Values.ToList();
    }

    /*
    功能：（Center.TeamMgrActor -> CenterPlayerMgrManager）更新在线快照中指定角色的跨服队伍 ID 绑定。
    */
    public void UpdateTeamBinding(long roleId, long teamId)
    {
        if (_onlineSnapshot.TryGetValue(roleId, out var onlinePlayer))
        {
            onlinePlayer.TeamId = teamId;
        }
    }

    /*
    功能：（Center.GuildMgrActor -> CenterPlayerMgrManager）更新在线快照中指定角色的公会 ID 绑定。
    */
    public void UpdateGuildBinding(long roleId, long guildId)
    {
        if (_onlineSnapshot.TryGetValue(roleId, out var onlinePlayer))
        {
            onlinePlayer.GuildId = guildId;
        }
    }

    /*
    功能：（Center 各领域 -> CenterPlayerMgrManager -> 目标 Game）查找角色当前所在 Game 节点并异步投递定向下行推送。
    */
    public void PushToRole(long roleId, IMessage pushMessage)
    {
        // 1. 查询在线快照，角色离线或节点号无效时直接忽略
        if (!_onlineSnapshot.TryGetValue(roleId, out var onlinePlayer) || onlinePlayer.CurrentNodeId <= 0)
        {
            return;
        }

        // 2. 解析协议号与序列化载荷，异步单向投递至角色当前所在的 Game 节点
        var msgId = (int)ClientMessageRegistry.ResolveMsgId(pushMessage);
        var bodyBytes = ByteString.CopyFrom(pushMessage.ToByteArray());
        var targetNodeId = onlinePlayer.CurrentNodeId;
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
        // 1. 解析下行消息协议号并序列化 Protobuf 载荷
        var msgId = (int)ClientMessageRegistry.ResolveMsgId(pushMessage);
        var bodyBytes = ByteString.CopyFrom(pushMessage.ToByteArray());

        // 2. 通过 Cluster 广播给集群内全部在线 Game 节点
        _cluster.PostAllGame((gameRpcClient, callOptions) =>
            gameRpcClient.BroadcastOnlineAsync(new GameBroadcastOnlineAsk
            {
                SectorId = sectorId,
                MsgId = msgId,
                Body = bodyBytes
            }, callOptions));
    }
}
