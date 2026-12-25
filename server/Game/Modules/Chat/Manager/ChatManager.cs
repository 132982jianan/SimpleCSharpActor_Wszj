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
 功能：6 频道聊天管理器，附近频道直接投递同进程 MapActor 广播，其余频道统一转发 Center.ChatActor。
 */
public sealed class ChatManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MapService _mapService = null!;
    [Inject] private IdService _idService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Game.MapActor / Center.ChatActor）发送多频道聊天消息：附近频道投递当前地图广播，其余频道转发 Center.ChatActor 路由与缓存。
     */
    public async Task HandleChatSendAsync(PlayerActor playerActor, ChatSendReq chatSendReq)
    {
        // 1. 读取角色状态并分流处理附近频道聊天
        var playerState = playerActor.MustState();
        var dbRole = playerState.DbRole;
        if (chatSendReq.Channel == (int)ChatChannel.Nearby)
        {
            // 1a. 校验消息文本非空并构造带全局唯一 ID 的聊天条目
            var content = (chatSendReq.Content ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(content))
            {
                _playerService.PushToPlayer(playerState, new ChatSendResp { Code = ErrorCode.ChatContentInvalid });
                return;
            }
            var chatEntry = new ChatMessageEntry
            {
                MsgUid = _idService.NextChatMsgUid(),
                Channel = chatSendReq.Channel,
                SenderRoleId = dbRole.RoleId,
                SenderSectorId = dbRole.SectorId,
                SenderName = dbRole.Name,
                SenderProfession = dbRole.Profession,
                Content = content,
                SendTime = GameClock.Global.NowMillis
            };

            // 1b. 投递至当前所在 MapActor 向周边玩家广播并回复发送者
            if (playerState.CurrentMapInstanceId > 0L)
            {
                _mapService.PostNearbyChat(playerState.CurrentMapInstanceId, dbRole.RoleId, chatEntry);
            }
            _playerService.PushToPlayer(playerState, new ChatSendResp { Code = ErrorCode.ErrOk, Message = chatEntry });
            return;
        }

        // 2. 非附近频道（世界/本服/公会/队伍/私聊）统一转发 Center.ChatActor 路由与缓存
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.ChatSendAsync(new CenterChatSendAsk
            {
                RoleId = dbRole.RoleId,
                SectorId = dbRole.SectorId,
                RoleName = dbRole.Name,
                Profession = dbRole.Profession,
                GuildId = dbRole.GuildId,
                TeamId = playerState.TeamId,
                Req = chatSendReq
            }, callOptions));

        // 3. 将发送回执或错误码推送给玩家
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new ChatSendResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.ChatActor）调用 Center 拉取指定聊天频道的历史消息并下发客户端。
     */
    public async Task HandleChatHistoryAsync(PlayerActor playerActor, ChatHistoryReq chatHistoryReq)
    {
        // 1. 携带角色区服、公会与队伍上下文向 Center.ChatActor 查询频道历史记录
        var playerState = playerActor.MustState();
        var dbRole = playerState.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.ChatHistoryAsync(new CenterChatHistoryAsk
            {
                RoleId = dbRole.RoleId,
                SectorId = dbRole.SectorId,
                GuildId = dbRole.GuildId,
                TeamId = playerState.TeamId,
                Req = chatHistoryReq
            }, callOptions));

        // 2. 下发历史聊天记录（异常时降级为空列表响应）
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new ChatHistoryResp { Code = ErrorCode.ErrOk, Channel = chatHistoryReq.Channel });
    }
}
