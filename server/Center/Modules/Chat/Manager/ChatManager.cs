using Center.Modules.Chat.Actor;
using Center.Modules.Player;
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
 功能：Center 多频道聊天（世界/本服/公会/队伍/私聊）管理器，运行于 ChatActor 邮箱上下文。
 聊天历史常驻 ChatActor 内存队列（首次查询按频道键从 Redis 懒恢复），发送消息即时写入内存并异步备份 Redis。
 */
public sealed class ChatManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;

    /*
     功能：（Center.ChatActor 邮箱内）获取或初始化 ChatActor 内存状态。
     */
    private static ChatActorState EnsureChatState(ChatActor chatActor)
    {
        if (chatActor.State is { } existingState)
        {
            return existingState;
        }

        var chatState = new ChatActorState();
        chatActor.SetState(chatState);
        return chatState;
    }

    /*
     功能：（Center.ChatActor 邮箱内 -> Center.CenterPlayerMgrService）校验聊天正文、更新内存频道历史、异步备份 Redis 并按频道路由广播。
     */
    public Task<CenterChatSendAnswer> HandleChatSendAsync(ChatActor chatActor, CenterChatSendAsk chatSendAsk)
    {
        // 1. 校验聊天内容非空且不超过全局配置长度上限
        var chatState = EnsureChatState(chatActor);
        var chatSendReq = chatSendAsk.Req ?? new ChatSendReq();
        var content = (chatSendReq.Content ?? string.Empty).Trim();
        var maxContentLen = _globalConfigModule.Current.ChatMaxContentLen;
        if (string.IsNullOrWhiteSpace(content) || content.Length > maxContentLen)
        {
            return Task.FromResult(new CenterChatSendAnswer
            {
                Ok = false,
                ErrorCode = (int)ErrorCode.ChatContentInvalid,
                Message = $"聊天内容长度需在 1~{maxContentLen} 字之间"
            });
        }

        // 2. 先校验频道前置条件（公会/队伍/私聊目标）
        var chatChannel = (ChatChannel)chatSendReq.Channel;
        switch (chatChannel)
        {
            case ChatChannel.World:
            case ChatChannel.Sector:
                break;
            case ChatChannel.Guild:
                if (chatSendAsk.GuildId <= 0L)
                {
                    return Task.FromResult(new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "您未加入公会" });
                }
                break;
            case ChatChannel.Team:
                if (chatSendAsk.TeamId <= 0L)
                {
                    return Task.FromResult(new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotInTeam, Message = "您未在队伍中" });
                }
                break;
            case ChatChannel.Private:
                if (chatSendReq.TargetRoleId <= 0L)
                {
                    return Task.FromResult(new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "请指定私聊目标" });
                }
                break;
            default:
                return Task.FromResult(new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的聊天频道" });
        }

        // 3. 分配消息 UID、写入 ChatActor 内存频道历史并异步备份至 Redis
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

        var historyKey = BuildHistoryKey(
            chatSendReq.Channel,
            chatSendAsk.SectorId,
            chatSendAsk.GuildId,
            chatSendAsk.TeamId,
            chatSendAsk.RoleId,
            chatSendReq.TargetRoleId);
        var historyLimit = Math.Max(10, _globalConfigModule.Current.ChatHistoryLimit);
        AppendHistoryToMemory(chatState, historyKey, chatEntry, historyLimit);
        _ = AppendHistoryToRedisAsync(historyKey, chatEntry.ToByteArray(), historyLimit);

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

        return Task.FromResult(new CenterChatSendAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new ChatSendResp { Code = ErrorCode.ErrOk, Message = chatEntry }
        });
    }

    /*
     功能：（Center.ChatActor 邮箱内）优先从内存频道队列读取最近聊天历史，仅在该频道首次查询时从 Redis 懒加载恢复一次。
     */
    public async Task<CenterChatHistoryAnswer> HandleChatHistoryAsync(ChatActor chatActor, CenterChatHistoryAsk chatHistoryAsk)
    {
        // 1. 构造频道历史键并按需从 Redis 首次懒恢复
        var chatState = EnsureChatState(chatActor);
        var chatHistoryReq = chatHistoryAsk.Req ?? new ChatHistoryReq();
        var historyKey = BuildHistoryKey(
            chatHistoryReq.Channel,
            chatHistoryAsk.SectorId,
            chatHistoryAsk.GuildId,
            chatHistoryAsk.TeamId,
            chatHistoryAsk.RoleId,
            chatHistoryReq.TargetRoleId);
        var historyLimit = Math.Max(10, _globalConfigModule.Current.ChatHistoryLimit);
        await EnsureChannelLoadedAsync(chatState, historyKey, historyLimit);

        // 2. 直接从内存频道历史队列组装下行列表响应
        var response = new ChatHistoryResp
        {
            Code = ErrorCode.ErrOk,
            Channel = chatHistoryReq.Channel
        };
        if (chatState.ChannelHistories.TryGetValue(historyKey, out var cachedMessages))
        {
            foreach (var chatEntry in cachedMessages)
            {
                response.Messages.Add(chatEntry);
            }
        }

        return new CenterChatHistoryAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.ChatActor 邮箱内）向内存频道队列追加单条消息并按上限裁剪。
     */
    private static void AppendHistoryToMemory(ChatActorState chatState, string historyKey, ChatMessageEntry chatEntry, int historyLimit)
    {
        if (!chatState.ChannelHistories.TryGetValue(historyKey, out var channelMessages))
        {
            channelMessages = new List<ChatMessageEntry>();
            chatState.ChannelHistories[historyKey] = channelMessages;
        }

        channelMessages.Add(chatEntry);
        if (channelMessages.Count > historyLimit)
        {
            channelMessages.RemoveRange(0, channelMessages.Count - historyLimit);
        }
    }

    /*
     功能：（Center.ChatActor 邮箱内 -> Redis）首次查询指定频道历史时从 Redis 恢复历史记录并与内存增量去重合并。
     */
    private static async Task EnsureChannelLoadedAsync(ChatActorState chatState, string historyKey, int historyLimit)
    {
        if (chatState.LoadedHistoryKeys.Contains(historyKey))
        {
            return;
        }

        var redisValues = await RedisManager.Global.Database.ListRangeAsync(historyKey, 0, historyLimit - 1);
        var mergedMessages = new List<ChatMessageEntry>();
        var seenMsgUids = new HashSet<long>();

        foreach (var redisValue in redisValues)
        {
            if (redisValue.IsNullOrEmpty)
            {
                continue;
            }
            try
            {
                var parsedEntry = ChatMessageEntry.Parser.ParseFrom((byte[])redisValue!);
                if (seenMsgUids.Add(parsedEntry.MsgUid))
                {
                    mergedMessages.Add(parsedEntry);
                }
            }
            catch
            {
            }
        }

        if (chatState.ChannelHistories.TryGetValue(historyKey, out var memoryMessages))
        {
            foreach (var memoryEntry in memoryMessages)
            {
                if (seenMsgUids.Add(memoryEntry.MsgUid))
                {
                    mergedMessages.Add(memoryEntry);
                }
            }
        }

        if (mergedMessages.Count > historyLimit)
        {
            mergedMessages.RemoveRange(0, mergedMessages.Count - historyLimit);
        }
        chatState.ChannelHistories[historyKey] = mergedMessages;
        chatState.LoadedHistoryKeys.Add(historyKey);
    }

    /*
     功能：（Center.ChatManager -> Redis）异步备份单条聊天消息至 Redis 列表并按上限裁剪。
     */
    private static async Task AppendHistoryToRedisAsync(string historyKey, byte[] serializedBytes, int historyLimit)
    {
        try
        {
            var redisDatabase = RedisManager.Global.Database;
            await redisDatabase.ListRightPushAsync(historyKey, serializedBytes);
            await redisDatabase.ListTrimAsync(historyKey, -historyLimit, -1);
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "聊天历史异步备份 Redis 失败: historyKey={HistoryKey}", historyKey);
        }
    }

    /*
     功能：（Center.ChatManager 内部工具）按聊天频道与归属维度生成稳定的 Redis 历史缓存键。
     */
    private static string BuildHistoryKey(int channel, int sectorId, long guildId, long teamId, long roleId, long targetRoleId)
    {
        var keyPrefix = RedisKeyDef.ChatHistoryPrefix.Key();
        return (ChatChannel)channel switch
        {
            ChatChannel.World => $"{keyPrefix}world",
            ChatChannel.Sector => $"{keyPrefix}sector:{sectorId}",
            ChatChannel.Guild => $"{keyPrefix}guild:{guildId}",
            ChatChannel.Team => $"{keyPrefix}team:{teamId}",
            ChatChannel.Private => $"{keyPrefix}pm:{Math.Min(roleId, targetRoleId)}:{Math.Max(roleId, targetRoleId)}",
            _ => $"{keyPrefix}misc:{sectorId}"
        };
    }
}
