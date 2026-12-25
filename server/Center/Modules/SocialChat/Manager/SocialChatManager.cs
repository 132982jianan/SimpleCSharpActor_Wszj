using Center.Modules.Player;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Id;
using Common.Modules.Mail;
using Common.Mongo;
using Common.Redis;
using Common.Time;
using Google.Protobuf;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.SocialChat.Manager;

/*
功能：Center 好友黑名单、多频道聊天（世界/本服/队伍/公会/私聊）与运维邮件管理器，运行于 Center 无状态社交请求上下文。
*/
public sealed class SocialChatManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private MailProtoManager _mailProtoManager = null!;

    /*
    功能：（CenterRpcImpl -> SocialChatManager）加载或初始化角色好友文档，结合在线快照组装好友、申请与黑名单列表返回。
    */
    public async Task<CenterFriendListAnswer> HandleFriendListAsync(CenterFriendListAsk listAsk)
    {
        // 1. 加载或首次创建该角色的好友持久化文档
        var dbFriend = await LoadOrCreateFriendDocAsync(listAsk.RoleId);
        var response = new FriendListResp { Code = ErrorCode.ErrOk };

        // 2. 分别转换好友列表、好友申请列表与黑名单列表并补齐实时在线状态
        foreach (var relation in dbFriend.Friends)
        {
            response.Friends.Add(ToFriendProto(relation));
        }
        foreach (var relation in dbFriend.Requests)
        {
            response.Requests.Add(ToFriendProto(relation));
        }
        foreach (var relation in dbFriend.Blacklist)
        {
            response.Blacklist.Add(ToFriendProto(relation));
        }

        // 3. 返回成功应答
        return new CenterFriendListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（CenterRpcImpl -> SocialChatManager）校验目标角色合法性后，分派执行申请/同意/拒绝/删除/拉黑/解除拉黑/赠礼并落库。
    */
    public async Task<CenterFriendActionAnswer> HandleFriendActionAsync(CenterFriendActionAsk actionAsk)
    {
        // 1. 校验目标角色 ID 非空、非本人且在角色表中存在
        var request = actionAsk.Req ?? new FriendActionReq();
        if (request.TargetRoleId <= 0L || request.TargetRoleId == actionAsk.RoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetRole = await GameDb.Global.DbRole.FindByIdAsync(request.TargetRoleId);
        if (targetRole is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在" };
        }

        // 2. 加载己方与目标双方的好友文档
        var myFriendDoc = await LoadOrCreateFriendDocAsync(actionAsk.RoleId);
        var targetFriendDoc = await LoadOrCreateFriendDocAsync(request.TargetRoleId);
        var intimacy = 0;

        // 3. 按操作类型分支处理关系变更并持久化落库：1=申请、2=同意、3=拒绝、4=删友、5=拉黑、6=解除拉黑、7=送礼增亲密度
        switch (request.ActionType)
        {
            case 1:
                if (myFriendDoc.Friends.Any(item => item.RoleId == request.TargetRoleId))
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
                }
                if (!targetFriendDoc.Requests.Any(item => item.RoleId == actionAsk.RoleId))
                {
                    targetFriendDoc.Requests.Add(new FriendRelationDoc
                    {
                        RoleId = actionAsk.RoleId,
                        SectorId = actionAsk.SectorId,
                        Name = actionAsk.RoleName,
                        Profession = actionAsk.Profession,
                        Level = actionAsk.Level,
                        CombatPower = actionAsk.CombatPower
                    });
                    await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                }
                break;
            case 2:
                myFriendDoc.Requests.RemoveAll(item => item.RoleId == request.TargetRoleId);
                if (!myFriendDoc.Friends.Any(item => item.RoleId == request.TargetRoleId))
                {
                    myFriendDoc.Friends.Add(FromRole(targetRole));
                }
                if (!targetFriendDoc.Friends.Any(item => item.RoleId == actionAsk.RoleId))
                {
                    targetFriendDoc.Friends.Add(new FriendRelationDoc
                    {
                        RoleId = actionAsk.RoleId,
                        SectorId = actionAsk.SectorId,
                        Name = actionAsk.RoleName,
                        Profession = actionAsk.Profession,
                        Level = actionAsk.Level,
                        CombatPower = actionAsk.CombatPower
                    });
                }
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;
            case 3:
                myFriendDoc.Requests.RemoveAll(item => item.RoleId == request.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;
            case 4:
                myFriendDoc.Friends.RemoveAll(item => item.RoleId == request.TargetRoleId);
                targetFriendDoc.Friends.RemoveAll(item => item.RoleId == actionAsk.RoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;
            case 5:
                myFriendDoc.Friends.RemoveAll(item => item.RoleId == request.TargetRoleId);
                if (!myFriendDoc.Blacklist.Any(item => item.RoleId == request.TargetRoleId))
                {
                    myFriendDoc.Blacklist.Add(FromRole(targetRole));
                }
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;
            case 6:
                myFriendDoc.Blacklist.RemoveAll(item => item.RoleId == request.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;
            case 7:
                var friendEntry = myFriendDoc.Friends.FirstOrDefault(item => item.RoleId == request.TargetRoleId);
                if (friendEntry is null)
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "对方不是您的好友" };
                }
                friendEntry.Intimacy += 10;
                intimacy = friendEntry.Intimacy;
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;
            default:
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "未知好友操作" };
        }

        // 4. 返回操作成功与最新亲密度结果
        return new CenterFriendActionAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new FriendActionResp { Code = ErrorCode.ErrOk, TargetRoleId = request.TargetRoleId, Intimacy = intimacy }
        };
    }

    /*
    功能：（CenterRpcImpl -> SocialChatManager -> Center.CenterPlayerMgrService）校验聊天正文、写入 Redis 频道历史并按频道向目标范围推送消息。
    */
    public async Task<CenterChatSendAnswer> HandleChatSendAsync(CenterChatSendAsk sendAsk)
    {
        // 1. 校验聊天内容非空且不超过全局配置长度上限
        var request = sendAsk.Req ?? new ChatSendReq();
        var content = (request.Content ?? string.Empty).Trim();
        var maxLen = _globalConfigModule.Current.ChatMaxContentLen;
        if (string.IsNullOrWhiteSpace(content) || content.Length > maxLen)
        {
            return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.ChatContentInvalid, Message = $"聊天内容长度需在 1~{maxLen} 字之间" };
        }

        // 2. 分配消息 UID、组装聊天条目并追加写入对应频道 Redis 历史队列
        var chatEntry = new ChatMessageEntry
        {
            MsgUid = _idService.NextChatMsgUid(),
            Channel = request.Channel,
            SenderRoleId = sendAsk.RoleId,
            SenderSectorId = sendAsk.SectorId,
            SenderName = sendAsk.RoleName,
            SenderProfession = sendAsk.Profession,
            TargetRoleId = request.TargetRoleId,
            Content = content,
            SendTime = GameClock.Global.NowMillis
        };

        var push = new ChatMessagePush { Message = chatEntry };
        var historyKey = BuildHistoryKey(request.Channel, sendAsk.SectorId, sendAsk.GuildId, sendAsk.TeamId, sendAsk.RoleId, request.TargetRoleId);
        await AppendHistoryAsync(historyKey, chatEntry);

        // 3. 按频道分发推送：世界/本服走全节点广播，公会/队伍/私聊走在线路由定向推送
        switch ((ChatChannel)request.Channel)
        {
            case ChatChannel.World:
                _playerMgrService.BroadcastOnline(0, push);
                break;
            case ChatChannel.Sector:
                _playerMgrService.BroadcastOnline(sendAsk.SectorId, push);
                break;
            case ChatChannel.Guild:
                if (sendAsk.GuildId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.GuildNotJoined, Message = "您未加入公会" };
                }
                foreach (var onlinePlayer in _playerMgrService.GetAllOnlineSnapshots())
                {
                    if (onlinePlayer.GuildId == sendAsk.GuildId)
                    {
                        _playerMgrService.PushToRole(onlinePlayer.RoleId, push);
                    }
                }
                break;
            case ChatChannel.Team:
                if (sendAsk.TeamId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.TeamNotInTeam, Message = "您未在队伍中" };
                }
                foreach (var onlinePlayer in _playerMgrService.GetAllOnlineSnapshots())
                {
                    if (onlinePlayer.TeamId == sendAsk.TeamId)
                    {
                        _playerMgrService.PushToRole(onlinePlayer.RoleId, push);
                    }
                }
                break;
            case ChatChannel.Private:
                if (request.TargetRoleId <= 0L)
                {
                    return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "请指定私聊目标" };
                }
                _playerMgrService.PushToRole(request.TargetRoleId, push);
                _playerMgrService.PushToRole(sendAsk.RoleId, push);
                break;
            default:
                return new CenterChatSendAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "不支持的聊天频道" };
        }

        // 4. 返回发送成功应答与完整消息体
        return new CenterChatSendAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new ChatSendResp { Code = ErrorCode.ErrOk, Message = chatEntry }
        };
    }

    /*
    功能：（CenterRpcImpl -> SocialChatManager -> Redis）按频道键从 Redis 列表拉取最近聊天历史并反序列化返回。
    */
    public async Task<CenterChatHistoryAnswer> HandleChatHistoryAsync(CenterChatHistoryAsk historyAsk)
    {
        // 1. 构造对应频道的 Redis 历史键并初始化返回体
        var request = historyAsk.Req ?? new ChatHistoryReq();
        var historyKey = BuildHistoryKey(request.Channel, historyAsk.SectorId, historyAsk.GuildId, historyAsk.TeamId, historyAsk.RoleId, request.TargetRoleId);
        var response = new ChatHistoryResp
        {
            Code = ErrorCode.ErrOk,
            Channel = request.Channel
        };

        // 2. 批量拉取最近上限条历史字节并逐条反序列化为 ChatMessageEntry
        var redisValues = await RedisManager.Global.Database.ListRangeAsync(historyKey, 0, _globalConfigModule.Current.ChatHistoryLimit - 1);
        foreach (var redisValue in redisValues)
        {
            if (redisValue.IsNullOrEmpty)
            {
                continue;
            }
            try
            {
                var bytes = (byte[])redisValue!;
                response.Messages.Add(ChatMessageEntry.Parser.ParseFrom(bytes));
            }
            catch
            {
            }
        }

        // 3. 返回频道历史记录应答
        return new CenterChatHistoryAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（Daemon -> Center.DaemonRpcImpl -> SocialChatManager -> Center.CenterPlayerMgrService）解析附件规格、筛选目标角色集合并批量落库与推送运维邮件。
    */
    public async Task<(bool Ok, string Message)> HandleOpsMailAsync(DaemonOpsMailAsk opsMailAsk)
    {
        // 1. 解析附件配置字符串并计算邮件发送与过期时间戳
        var attachments = ParseAttachments(opsMailAsk.AttachmentsSpec);
        var nowMillis = GameClock.Global.NowMillis;
        var expireAt = nowMillis + 30L * 86_400_000L;

        // 2. 确定目标收件人列表：支持定向单角色、单区服全量或全服全量发放
        List<long> receiverRoleIds;
        if (opsMailAsk.TargetRoleId > 0L)
        {
            receiverRoleIds = [opsMailAsk.TargetRoleId];
        }
        else
        {
            var filter = opsMailAsk.SectorId > 0
                ? Builders<DbRole>.Filter.Where(role => !role.Deleted && role.SectorId == opsMailAsk.SectorId)
                : Builders<DbRole>.Filter.Where(role => !role.Deleted);
            var roles = await GameDb.Global.DbRole.Raw.Find(filter).Project(role => role.RoleId).ToListAsync();
            receiverRoleIds = roles;
        }

        // 3. 为每个收件人生成唯一邮件文档落库，并向在线角色即时推送新邮件红点
        foreach (var receiverRoleId in receiverRoleIds)
        {
            var mailId = await _idService.NextMailIdAsync();
            var dbMail = new DbMail
            {
                MailId = mailId,
                ReceiverRoleId = receiverRoleId,
                SectorId = opsMailAsk.SectorId,
                Title = opsMailAsk.Title,
                Content = opsMailAsk.Content,
                SenderName = "官方运维中心",
                SendTime = nowMillis,
                ExpireAt = expireAt,
                Attachments = attachments.Select(item => new MailAttachmentDoc { ItemId = item.ItemId, Count = item.Count }).ToList()
            };
            await GameDb.Global.DbMail.InsertAsync(dbMail);
            _playerMgrService.PushToRole(receiverRoleId, new MailNewPush { Mail = _mailProtoManager.BuildMailEntry(dbMail) });
        }

        // 4. 返回发送汇总结果供 Daemon 运维接口展示
        return (true, $"已成功发送运维邮件给 {receiverRoleIds.Count} 名角色");
    }

    /*
    功能：（SocialChatManager -> Redis）将单条聊天消息右推入频道历史列表并按配置上限裁剪保留尾部。
    */
    private async Task AppendHistoryAsync(string historyKey, ChatMessageEntry chatEntry)
    {
        // 1. 序列化聊天消息并追加至 Redis 列表尾部
        var database = RedisManager.Global.Database;
        await database.ListRightPushAsync(historyKey, chatEntry.ToByteArray());

        // 2. 按全局历史上限裁剪列表，仅保留最近若干条记录
        var limit = Math.Max(10, _globalConfigModule.Current.ChatHistoryLimit);
        await database.ListTrimAsync(historyKey, -limit, -1);
    }

    /*
    功能：（SocialChatManager 内部工具）按聊天频道与归属维度生成稳定的 Redis 历史缓存键。
    */
    private static string BuildHistoryKey(int channel, int sectorId, long guildId, long teamId, long roleId, long targetRoleId)
    {
        var prefix = RedisKeyDef.ChatHistoryPrefix.Key();
        return (ChatChannel)channel switch
        {
            ChatChannel.World => $"{prefix}world",
            ChatChannel.Sector => $"{prefix}sector:{sectorId}",
            ChatChannel.Guild => $"{prefix}guild:{guildId}",
            ChatChannel.Team => $"{prefix}team:{teamId}",
            ChatChannel.Private => $"{prefix}pm:{Math.Min(roleId, targetRoleId)}:{Math.Max(roleId, targetRoleId)}",
            _ => $"{prefix}misc:{sectorId}"
        };
    }

    /*
    功能：（SocialChatManager -> MongoDB）查询指定角色好友文档，不存在时自动创建空文档并落库返回。
    */
    private static async Task<DbFriend> LoadOrCreateFriendDocAsync(long roleId)
    {
        // 1. 优先从 MongoDB 读取既有好友文档
        var existing = await GameDb.Global.DbFriend.FindByIdAsync(roleId);
        if (existing is not null)
        {
            return existing;
        }

        // 2. 不存在时初始化空好友文档并插入落库
        var created = new DbFriend { RoleId = roleId };
        await GameDb.Global.DbFriend.InsertAsync(created);
        return created;
    }

    /*
    功能：（SocialChatManager 内部转换）结合在线快照将好友关系子文档转换为下行 FriendEntry。
    */
    private FriendEntry ToFriendProto(FriendRelationDoc relationDoc)
    {
        var onlineSnapshot = _playerMgrService.TryGetOnlineSnapshot(relationDoc.RoleId);
        return new FriendEntry
        {
            RoleId = relationDoc.RoleId,
            SectorId = relationDoc.SectorId,
            Name = onlineSnapshot?.Name ?? relationDoc.Name,
            Profession = onlineSnapshot?.Profession ?? relationDoc.Profession,
            Level = onlineSnapshot?.Level ?? relationDoc.Level,
            CombatPower = onlineSnapshot?.CombatPower ?? relationDoc.CombatPower,
            Intimacy = relationDoc.Intimacy,
            Online = onlineSnapshot is not null
        };
    }

    /*
    功能：（SocialChatManager 内部转换）将角色持久化文档转换为好友关系快照子文档。
    */
    private static FriendRelationDoc FromRole(DbRole dbRole)
    {
        return new FriendRelationDoc
        {
            RoleId = dbRole.RoleId,
            SectorId = dbRole.SectorId,
            Name = dbRole.Name,
            Profession = dbRole.Profession,
            Level = dbRole.Level,
            CombatPower = dbRole.CombatPower
        };
    }

    /*
    功能：（SocialChatManager 内部工具）解析形如 "itemId:count,..." 的运维邮件附件字符串为附件文档列表。
    */
    private static List<MailAttachmentDoc> ParseAttachments(string spec)
    {
        // 1. 空字符串直接返回空附件列表
        var result = new List<MailAttachmentDoc>();
        if (string.IsNullOrWhiteSpace(spec))
        {
            return result;
        }

        // 2. 按逗号与冒号切分并校验道具 ID 与正数量后收集
        foreach (var token in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = token.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out var itemId) && long.TryParse(parts[1], out var count) && count > 0L)
            {
                result.Add(new MailAttachmentDoc { ItemId = itemId, Count = count });
            }
        }
        return result;
    }
}
