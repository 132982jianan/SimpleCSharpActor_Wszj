using Common.Di;
using Common.Modules.Id;
using Common.Rpc;
using Common.Time;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Chat.Manager;

/*
 功能：好友黑名单与 6 频道聊天管理器，附近频道直接投递同进程 MapActor 广播，其余社交与聊天请求统一转发 Center.SocialChatService。
 */
public sealed class ChatManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MapService _mapService = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）向 Center 查询角色好友与黑名单列表并下发客户端。
     */
    public async Task HandleFriendListAsync(PlayerActor playerActor, FriendListReq req)
    {
        // 1. 向 Center 发起好友列表查询 RPC
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.FriendListAsync(new CenterFriendListAsk
            {
                RoleId = state.DbRole.RoleId,
                Req = req
            }, callOptions));

        // 2. 将查询结果或降级错误码推送给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new FriendListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）携带角色基础快照调用 Center 执行好友关系变更操作。
     */
    public async Task HandleFriendActionAsync(PlayerActor playerActor, FriendActionReq req)
    {
        // 1. 提取角色实时快照并向 Center 发起好友操作 RPC
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.FriendActionAsync(new CenterFriendActionAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Profession = role.Profession,
                Level = role.Level,
                CombatPower = role.CombatPower,
                Req = req
            }, callOptions));

        // 2. 下发好友操作回执给客户端
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new FriendActionResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / Center.SocialChatService）发送多频道聊天消息：附近频道投递当前地图广播，其余频道转发 Center 路由与存档。
     */
    public async Task HandleChatSendAsync(PlayerActor playerActor, ChatSendReq req)
    {
        // 1. 读取角色状态并分流处理附近频道聊天
        var state = playerActor.MustState();
        var role = state.DbRole;
        if (req.Channel == (int)ChatChannel.Nearby)
        {
            // 1a. 校验消息文本非空并构造带全局唯一 ID 的聊天条目
            var content = (req.Content ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(content))
            {
                _playerService.PushToPlayer(state, new ChatSendResp { Code = ErrorCode.ChatContentInvalid });
                return;
            }
            var chatEntry = new ChatMessageEntry
            {
                MsgUid = _idService.NextChatMsgUid(),
                Channel = req.Channel,
                SenderRoleId = role.RoleId,
                SenderSectorId = role.SectorId,
                SenderName = role.Name,
                SenderProfession = role.Profession,
                Content = content,
                SendTime = GameClock.Global.NowMillis
            };

            // 1b. 投递至当前所在 MapActor 向周边玩家广播并回复发送者
            if (state.CurrentMapInstanceId > 0L)
            {
                _mapService.PostNearbyChat(state.CurrentMapInstanceId, role.RoleId, chatEntry);
            }
            _playerService.PushToPlayer(state, new ChatSendResp { Code = ErrorCode.ErrOk, Message = chatEntry });
            return;
        }

        // 2. 非附近频道（世界/本服/公会/队伍/私聊等）统一转发 Center 路由与存储
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.ChatSendAsync(new CenterChatSendAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Profession = role.Profession,
                GuildId = role.GuildId,
                TeamId = state.TeamId,
                Req = req
            }, callOptions));

        // 3. 将发送回执或错误码推送给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new ChatSendResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.SocialChatService）调用 Center 拉取指定聊天频道的历史消息并下发客户端。
     */
    public async Task HandleChatHistoryAsync(PlayerActor playerActor, ChatHistoryReq req)
    {
        // 1. 携带角色区服、公会与队伍上下文向 Center 查询频道历史记录
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.ChatHistoryAsync(new CenterChatHistoryAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                GuildId = role.GuildId,
                TeamId = state.TeamId,
                Req = req
            }, callOptions));

        // 2. 下发历史聊天记录（异常时降级为空列表响应）
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new ChatHistoryResp { Code = ErrorCode.ErrOk, Channel = req.Channel });
    }
}
