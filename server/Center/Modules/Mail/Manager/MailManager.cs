using Center.Modules.Mail.Actor;
using Center.Modules.Player;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Id;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.Mail.Manager;

/*
 功能：Center 邮件领域核心管理器，运行于 MailActor 邮箱上下文。
 按 RoleId 首次读箱懒加载一次 MongoDB 至内存缓存，后续查询全走内存；发件、领奖与删除先改内存再落库。
 */
public sealed class MailManager
{
    private const int MailListPageLimit = 50;
    private const long DefaultExpireDurationMillis = 30L * 86_400_000L;

    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private MailProtoManager _mailProtoManager = null!;

    /*
     功能：（Center.MailActor 邮箱内）首次读箱时从 MongoDB 按 RoleId 懒加载未过期邮件至内存态，后续查询零查库。
     */
    private static async Task EnsureLoadedAsync(long receiverRoleId, MailActorState mailState, long nowMillis)
    {
        if (mailState.LoadedFromDb)
        {
            return;
        }

        var persistedMails = await GameDb.Global.DbMail.Raw
            .Find(dbMail => dbMail.ReceiverRoleId == receiverRoleId && dbMail.ExpireAt > nowMillis)
            .ToListAsync();
        foreach (var persistedMail in persistedMails)
        {
            if (!mailState.Mails.ContainsKey(persistedMail.MailId))
            {
                mailState.Mails[persistedMail.MailId] = persistedMail;
            }
        }

        mailState.LoadedFromDb = true;
    }

    /*
     功能：（Center.MailActor 邮箱内）清理内存态中已过期的邮件并同步删除数据库对应记录。
     */
    private static async Task PruneExpiredMailsAsync(MailActorState mailState, long nowMillis)
    {
        List<long>? expiredMailIds = null;
        foreach (var mailPair in mailState.Mails)
        {
            if (mailPair.Value.ExpireAt <= nowMillis)
            {
                expiredMailIds ??= new List<long>();
                expiredMailIds.Add(mailPair.Key);
            }
        }

        if (expiredMailIds is null)
        {
            return;
        }

        // 先移除内存，再批量删除数据库过期邮件
        foreach (var expiredMailId in expiredMailIds)
        {
            mailState.Mails.Remove(expiredMailId);
        }
        await GameDb.Global.DbMail.Raw.DeleteManyAsync(
            Builders<DbMail>.Filter.In(dbMail => dbMail.MailId, expiredMailIds));
    }

    /*
     功能：（Center.MailActor 邮箱内）从内存态拉取角色最近 50 封有效邮件并组装下行列表响应。
     */
    public async Task<CenterMailListAnswer> HandleMailListAsync(MailActor mailActor, CenterMailListAsk mailListAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        await PruneExpiredMailsAsync(mailState, nowMillis);

        // 2. 按发送时间倒序取最近 50 封有效邮件并组装协议
        var response = new MailListResp { Code = ErrorCode.ErrOk };
        var latestMails = mailState.Mails.Values
            .OrderByDescending(dbMail => dbMail.SendTime)
            .ThenByDescending(dbMail => dbMail.MailId)
            .Take(MailListPageLimit);
        foreach (var dbMail in latestMails)
        {
            response.Mails.Add(_mailProtoManager.BuildMailEntry(dbMail));
        }

        return new CenterMailListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.MailActor 邮箱内）串行在内存中标记单封或全部未领邮件为已读已领并同步更新数据库，返回附件明细供 Game 侧发奖。
     */
    public async Task<CenterMailClaimAnswer> HandleMailClaimAsync(MailActor mailActor, CenterMailClaimAsk mailClaimAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        await PruneExpiredMailsAsync(mailState, nowMillis);

        // 2. 在单角色串行内存中筛选待领取邮件集合
        var mailClaimReq = mailClaimAsk.Req ?? new MailClaimReq();
        var unclaimedMails = new List<DbMail>();
        if (mailClaimReq.MailId > 0L)
        {
            if (mailState.Mails.TryGetValue(mailClaimReq.MailId, out var targetMail) && !targetMail.Claimed)
            {
                unclaimedMails.Add(targetMail);
            }
        }
        else
        {
            foreach (var dbMail in mailState.Mails.Values.OrderByDescending(item => item.SendTime))
            {
                if (!dbMail.Claimed)
                {
                    unclaimedMails.Add(dbMail);
                }
            }
        }

        if (unclaimedMails.Count == 0)
        {
            return new CenterMailClaimAnswer
            {
                Ok = true,
                ErrorCode = (int)ErrorCode.ErrOk,
                Resp = new MailClaimResp
                {
                    Code = mailClaimReq.MailId > 0L ? ErrorCode.MailAlreadyClaimed : ErrorCode.ErrOk
                }
            };
        }

        // 3. 先更新内存为已读已领并收集附件明细，再批量更新数据库状态
        var response = new MailClaimResp { Code = ErrorCode.ErrOk };
        var claimedMailIds = new List<long>(unclaimedMails.Count);
        foreach (var dbMail in unclaimedMails)
        {
            dbMail.Claimed = true;
            dbMail.Read = true;
            claimedMailIds.Add(dbMail.MailId);
            response.ClaimedIds.Add(dbMail.MailId);
            foreach (var attachmentDoc in dbMail.Attachments)
            {
                response.Rewards.Add(_mailProtoManager.BuildAttachmentProto(attachmentDoc));
            }
        }

        var claimFilter = Builders<DbMail>.Filter.In(dbMail => dbMail.MailId, claimedMailIds);
        var claimUpdate = Builders<DbMail>.Update
            .Set(dbMail => dbMail.Claimed, true)
            .Set(dbMail => dbMail.Read, true);
        await GameDb.Global.DbMail.Raw.UpdateManyAsync(claimFilter, claimUpdate);

        return new CenterMailClaimAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.MailActor 邮箱内）先从内存删除指定邮件或全部已领邮件，再批量删除数据库记录。
     */
    public async Task<CenterMailDeleteAnswer> HandleMailDeleteAsync(MailActor mailActor, CenterMailDeleteAsk mailDeleteAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        await PruneExpiredMailsAsync(mailState, nowMillis);

        // 2. 筛选待删除的邮件 ID 列表
        var mailDeleteReq = mailDeleteAsk.Req ?? new MailDeleteReq();
        var deletedMailIds = new List<long>();
        if (mailDeleteReq.MailId > 0L)
        {
            if (mailState.Mails.ContainsKey(mailDeleteReq.MailId))
            {
                deletedMailIds.Add(mailDeleteReq.MailId);
            }
        }
        else
        {
            foreach (var mailPair in mailState.Mails)
            {
                if (mailPair.Value.Claimed)
                {
                    deletedMailIds.Add(mailPair.Key);
                }
            }
        }

        // 3. 先移除内存缓存，再批量删除数据库记录
        if (deletedMailIds.Count > 0)
        {
            foreach (var deletedMailId in deletedMailIds)
            {
                mailState.Mails.Remove(deletedMailId);
            }
            await GameDb.Global.DbMail.Raw.DeleteManyAsync(
                Builders<DbMail>.Filter.In(dbMail => dbMail.MailId, deletedMailIds));
        }

        var response = new MailDeleteResp { Code = ErrorCode.ErrOk };
        response.DeletedIds.AddRange(deletedMailIds);
        return new CenterMailDeleteAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.MailActor 邮箱内）先写入新邮件至内存态再落库，并向在线角色推送 MailNewPush。
     */
    public async Task<MailSendAnswer> HandleMailSendAsync(MailActor mailActor, MailSendAsk mailSendAsk)
    {
        // 1. 获取当前角色 MailActor 内存态（发件无需提前触发历史邮件查库）
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;

        // 2. 从内存分段发号器分配全局唯一邮件 ID 并组装邮件文档
        var mailId = await _idService.NextMailIdAsync();
        var sendTime = mailSendAsk.SendTime > 0L ? mailSendAsk.SendTime : nowMillis;
        var expireAt = mailSendAsk.ExpireAt > 0L ? mailSendAsk.ExpireAt : sendTime + DefaultExpireDurationMillis;
        var dbMail = new DbMail
        {
            MailId = mailId,
            ReceiverRoleId = mailActor.Id.RoleId,
            SectorId = mailSendAsk.SectorId,
            Title = mailSendAsk.Title,
            Content = mailSendAsk.Content,
            SenderName = string.IsNullOrWhiteSpace(mailSendAsk.SenderName) ? "系统邮件" : mailSendAsk.SenderName,
            SendTime = sendTime,
            ExpireAt = expireAt
        };
        foreach (var attachmentPair in mailSendAsk.Attachments)
        {
            dbMail.Attachments.Add(new MailAttachmentDoc
            {
                ItemId = attachmentPair.Key,
                Count = attachmentPair.Value
            });
        }

        // 3. 先写入内存缓存再落库，随后向在线收件人实时推送新邮件红点
        mailState.Mails[mailId] = dbMail;
        await GameDb.Global.DbMail.InsertAsync(dbMail);

        _playerMgrService.PushToRole(mailActor.Id.RoleId, new MailNewPush
        {
            Mail = _mailProtoManager.BuildMailEntry(dbMail)
        });

        return new MailSendAnswer
        {
            Ok = true,
            MailId = mailId
        };
    }

    /*
     功能：（Center.MailService -> MailManager）解析运维邮件收件人角色 ID 列表（支持单角色定向、单区服与全服发放）。
     */
    public async Task<List<long>> ResolveOpsMailReceiverRoleIdsAsync(DaemonOpsMailAsk opsMailAsk)
    {
        // 1. 指定单个收件角色时免查库直接返回
        if (opsMailAsk.TargetRoleId > 0L)
        {
            return [opsMailAsk.TargetRoleId];
        }

        // 2. 全服或单区服运维群发时按删除标记与区服筛选目标角色 ID
        var filterDefinition = opsMailAsk.SectorId > 0
            ? Builders<DbRole>.Filter.Where(dbRole => !dbRole.Deleted && dbRole.SectorId == opsMailAsk.SectorId)
            : Builders<DbRole>.Filter.Where(dbRole => !dbRole.Deleted);
        return await GameDb.Global.DbRole.Raw.Find(filterDefinition).Project(dbRole => dbRole.RoleId).ToListAsync();
    }

    /*
     功能：（Center.MailService -> MailManager）解析形如 "itemId:count,..." 的运维邮件附件字符串为附件文档列表。
     */
    public List<MailAttachmentDoc> ParseAttachments(string attachmentsSpec)
    {
        var attachments = new List<MailAttachmentDoc>();
        if (string.IsNullOrWhiteSpace(attachmentsSpec))
        {
            return attachments;
        }

        foreach (var token in attachmentsSpec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokenParts = token.Split(':');
            if (tokenParts.Length == 2
                && int.TryParse(tokenParts[0], out var itemId)
                && long.TryParse(tokenParts[1], out var itemCount)
                && itemCount > 0L)
            {
                attachments.Add(new MailAttachmentDoc { ItemId = itemId, Count = itemCount });
            }
        }
        return attachments;
    }
}
