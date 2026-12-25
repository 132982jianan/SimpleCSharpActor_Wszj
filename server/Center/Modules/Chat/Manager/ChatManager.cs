using Center.Modules.Chat.Actor;
using Center.Modules.Cache.CenterPlayerInfo;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Id;
using Common.Redis;
using Common.Time;
using Google.Protobuf;
using Proto;
using Rpc;
using Serilog;

namespace Center.Modules.Chat.Manager;

/*
 功能：Center 单频道聊天（世界/本服/公会/队伍/私聊）管理器，运行于按频道键分片的 ChatActor 邮箱上下文。
 每个 ChatActor 仅独占维护自身频道的最近历史队列（首次访问从 Redis 懒恢复一次），不同频道间 100% 并发互不阻塞。
 */
public sealed class ChatManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;

    /*
     功能：（Center.ChatActor 邮箱内）获取或初始化当前频道聊天状态：首次访问时从 Redis 恢复该频道历史并写入 Actor State。
     */
    private static async Task<ChatActorState> EnsureChatStateAsync(ChatActor chatActor, int historyLimit)
    {
        if (chatActor.State is { } existingState)
        {
            return existingState;
        }

        var chatState = new ChatActorState();
        var redisKey = BuildRedisHistoryKey(chatActor.Id.ChannelKey);
        var redisValues = await RedisManager.Global.Database.ListRangeAsync(redisKey, 0, historyLimit - 1);
        foreach (var redisValue in redisValues)
        {
            if (redisValue.IsNullOrEmpty)
            {
                continue;
            }
            try
            {
                chatState.Messages.Add(ChatMessageEntry.Parser.ParseFrom((byte[])redisValue!));
            }
            catch
            {
            }
        }

        if (chatState.Messages.Count > historyLimit)
        {
            chatState.Messages.RemoveRange(0, chatState.Messages.Count - historyLimit);
        }

        chatActor.SetState(chatState);
        return chatState;
    }

    /*
     功能：（Center.ChatService / ChatManager 共用）按聊天频道与归属维度生成稳定的分片频道键。
     */
    public static string ResolveChannelKey(int channel, int sectorId, long guildId, long teamId, long roleId, long targetRoleId)
    {
        return (ChatChannel)channel switch
        {
            ChatChannel.World => "world",
            ChatChannel.Sector => $"sector:{sectorId}",
            ChatChannel.Guild => $"guild:{guildId}",
            ChatChannel.Team => $"team:{teamId}",
            ChatChannel.Private => $"pm:{Math.Min(roleId, targetRoleId)}:{Math.Max(roleId, targetRoleId)}",
            _ => $"misc:{sectorId}"
        };
    }

    /*
     功能：（Center.ChatActor 邮箱内 -> Center.CenterPlayerInfoService）校验聊天正文、更新当前频道内存历史、异步备份 Redis 并按频道路由广播。
     */
    public async Task<CenterChatSendAnswer> HandleChatSendAsync(ChatActor chatActor, CenterChatSendAsk chatSendAsk)
    {
        // 1. 校验聊天内容非空且不超过全局配置长度上限
        var chatSendReq = chatSendAsk.Req ?? new ChatSendReq();
        var content = (chatSendReq.Content ?? string.Empty).Trim();
        var maxContentLen = _globalConfigModule.Current.ChatMaxContentLen;
        if (string.IsNullOrWhiteSpace(content) || content.Length > maxContentLen)
        {
            return new CenterChatSendAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ChatContentInvalid,
                Message = $"聊天内容长度需在 1~{maxContentLen} 字之间"
            };
        }

        // 2. 校验频道前置条件（公会/队伍/私聊目标）
        var chatChannel = (ChatChannel)chatSendReq.Channel;
        switch (chatChannel)
        {
            case ChatChannel.World:
            case ChatChannel.Sector:
                break;
            case ChatChannel.Guild:
                if (chatSendAsk.GuildId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "您未加入公会" };
                }
                break;
            case ChatChannel.Team:
                if (chatSendAsk.TeamId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotInTeam, Message = "您未在队伍中" };
                }
                break;
            case ChatChannel.Private:
                if (chatSendReq.TargetRoleId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "请指定私聊目标" };
                }
                break;
            default:
                return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的聊天频道" };
        }

        // 3. 获取或初始化当前频道状态，追加消息至内存队列并异步备份 Redis
        var historyLimit = Math.Max(10, _globalConfigModule.Current.ChatHistoryLimit);
        var chatState = await EnsureChatStateAsync(chatActor, historyLimit);
        var chatEntry = new ChatMessageEntry
        {
            MsgUid = _idService.NextChatMsgUid(),
            Channel = chatSendReq.Channel,
            SenderRoleId = chatSendAsk.RoleId,
            SenderSectorId = chatSendAsk.SectorId,
            SenderName = chatSendAsk.RoleName,
            SenderProfession = chatSendAsk.Profession,
            TargetRoleId = chatSendReq.TargetRoleId,
            Content = content,
            SendTime = GameClock.Global.NowMillis
        };

        chatState.Messages.Add(chatEntry);
        if (chatState.Messages.Count > historyLimit)
        {
            chatState.Messages.RemoveRange(0, chatState.Messages.Count - historyLimit);
        }

        var redisKey = BuildRedisHistoryKey(chatActor.Id.ChannelKey);
        _ = AppendHistoryToRedisAsync(redisKey, chatEntry.ToByteArray(), historyLimit);

        // 4. 按频道分发在线广播或定向推送
        var chatPush = new ChatMessagePush { Message = chatEntry };
        switch (chatChannel)
        {
            case ChatChannel.World:
                _playerMgrService.BroadcastOnline(0, chatPush);
                break;
            case ChatChannel.Sector:
                _playerMgrService.BroadcastOnline(chatSendAsk.SectorId, chatPush);
                break;
            case ChatChannel.Guild:
                foreach (var onlinePlayer in _playerMgrService.GetAllOnlineSnapshots())
                {
                    if (onlinePlayer.GuildId == chatSendAsk.GuildId)
                    {
                        _playerMgrService.PushToRole(onlinePlayer.RoleId, chatPush);
                    }
                }
                break;
            case ChatChannel.Team:
                foreach (var onlinePlayer in _playerMgrService.GetAllOnlineSnapshots())
                {
                    if (onlinePlayer.TeamId == chatSendAsk.TeamId)
                    {
                        _playerMgrService.PushToRole(onlinePlayer.RoleId, chatPush);
                    }
                }
                break;
            case ChatChannel.Private:
                _playerMgrService.PushToRole(chatSendReq.TargetRoleId, chatPush);
                _playerMgrService.PushToRole(chatSendAsk.RoleId, chatPush);
                break;
        }

        return new CenterChatSendAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new ChatSendResp { Code = ErrorCode.ErrOk, Message = chatEntry }
        };
    }

    /*
     功能：（Center.ChatActor 邮箱内）从当前频道内存队列直接读取最近聊天历史并返回。
     */
    public async Task<CenterChatHistoryAnswer> HandleChatHistoryAsync(ChatActor chatActor, CenterChatHistoryAsk chatHistoryAsk)
    {
        var chatHistoryReq = chatHistoryAsk.Req ?? new ChatHistoryReq();
        var historyLimit = Math.Max(10, _globalConfigModule.Current.ChatHistoryLimit);
        var chatState = await EnsureChatStateAsync(chatActor, historyLimit);

        var response = new ChatHistoryResp
        {
            Code = ErrorCode.ErrOk,
            Channel = chatHistoryReq.Channel
        };
        foreach (var chatEntry in chatState.Messages)
        {
            response.Messages.Add(chatEntry);
        }

        return new CenterChatHistoryAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.ChatManager -> Redis）异步备份单条聊天消息至 Redis 列表并按上限裁剪。
     */
    private static async Task AppendHistoryToRedisAsync(string redisKey, byte[] serializedBytes, int historyLimit)
    {
        try
        {
            var redisDatabase = RedisManager.Global.Database;
            await redisDatabase.ListRightPushAsync(redisKey, serializedBytes);
            await redisDatabase.ListTrimAsync(redisKey, -historyLimit, -1);
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "聊天历史异步备份 Redis 失败: redisKey={RedisKey}", redisKey);
        }
    }

    private static string BuildRedisHistoryKey(string channelKey)
    {
        return $"{RedisKeyDef.ChatHistoryPrefix.Key()}{channelKey}";
    }
}
