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
using Serilog;

namespace Center.Modules.Mail.Manager;

/*
 功能：Center 邮件领域核心管理器，运行于 MailActor 邮箱上下文。
 读/领/删/发全链路均操作 MailActor 独占内存缓存，仅在首次读箱时按 RoleId 懒加载一次 MongoDB，
 所有写入与删除变更通过周期性 BulkWrite 与优雅停服统一异步刷盘，避免热路径直接阻塞查写数据库。
 */
public sealed class MailManager
{
    private const int MailListPageLimit = 50;
    private const long DefaultExpireDurationMillis = 30L * 86_400_000L;
    private const long IdleEvictMillis = 10L * 60_000L;

    [Inject] private IdService _idService = null!;
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private MailProtoManager _mailProtoManager = null!;

    /*
     功能：（Center.MailActor 邮箱内）首次读箱时从 MongoDB 按 RoleId 懒加载未过期邮件至内存态，后续读写零查库。
     */
    private static async Task EnsureLoadedAsync(long receiverRoleId, MailActorState mailState, long nowMillis)
    {
        // 1. 已加载过则直接复用内存缓存
        if (mailState.LoadedFromDb)
        {
            return;
        }

        // 2. 按接收者与未过期条件拉取历史邮件，合并时保留内存中尚未刷盘的新增与删除状态
        var persistedMails = await GameDb.Global.DbMail.Raw
            .Find(dbMail => dbMail.ReceiverRoleId == receiverRoleId && dbMail.ExpireAt > nowMillis)
            .ToListAsync();
        foreach (var persistedMail in persistedMails)
        {
            if (!mailState.Mails.ContainsKey(persistedMail.MailId)
                && !mailState.DirtyDeleteIds.Contains(persistedMail.MailId))
            {
                mailState.Mails[persistedMail.MailId] = persistedMail;
            }
        }

        // 3. 标记该角色邮箱已完成初始化加载
        mailState.LoadedFromDb = true;
    }

    /*
     功能：（Center.MailActor 邮箱内）清理内存态中已过期的邮件并登记至待批量删除集合。
     */
    private static void PruneExpiredMails(MailActorState mailState, long nowMillis)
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

        foreach (var expiredMailId in expiredMailIds)
        {
            mailState.Mails.Remove(expiredMailId);
            mailState.DirtyUpsertIds.Remove(expiredMailId);
            mailState.DirtyDeleteIds.Add(expiredMailId);
        }
    }

    /*
     功能：（Center.MailActor 邮箱内 -> MongoDB）将当前角色邮箱积累的新增、更新与删除变更合并为单次 BulkWrite 异步落库。
     */
    private static async Task FlushDirtyToDbAsync(long receiverRoleId, MailActorState mailState)
    {
        // 1. 无脏数据直接跳过数据库交互
        if (!mailState.HasPendingChanges)
        {
            return;
        }

        // 2. 组装待覆盖写入与待批量删除的写模型集合
        var writeModels = new List<WriteModel<DbMail>>(mailState.DirtyUpsertIds.Count + 1);
        foreach (var dirtyMailId in mailState.DirtyUpsertIds)
        {
            if (mailState.Mails.TryGetValue(dirtyMailId, out var dbMail))
            {
                var filterDefinition = Builders<DbMail>.Filter.Eq(item => item.MailId, dirtyMailId);
                writeModels.Add(new ReplaceOneModel<DbMail>(filterDefinition, dbMail) { IsUpsert = true });
            }
        }

        if (mailState.DirtyDeleteIds.Count > 0)
        {
            var deleteMailIds = mailState.DirtyDeleteIds.ToList();
            var deleteFilter = Builders<DbMail>.Filter.In(item => item.MailId, deleteMailIds);
            writeModels.Add(new DeleteManyModel<DbMail>(deleteFilter));
        }

        // 3. 执行单次无序批量写库，成功后清空脏标记；若失败保留脏标记待下次周期重试
        try
        {
            if (writeModels.Count > 0)
            {
                await GameDb.Global.DbMail.Raw.BulkWriteAsync(writeModels, new BulkWriteOptions { IsOrdered = false });
            }
            mailState.DirtyUpsertIds.Clear();
            mailState.DirtyDeleteIds.Clear();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "MailActor({RoleId}) 批量刷盘失败，保留脏标记等待重试 (upserts={Upserts}, deletes={Deletes})",
                receiverRoleId, mailState.DirtyUpsertIds.Count, mailState.DirtyDeleteIds.Count);
        }
    }

    /*
     功能：（Center.MailActor 邮箱内）从内存态拉取角色最近 50 封有效邮件并组装下行列表响应。
     */
    public async Task<CenterMailListAnswer> HandleMailListAsync(MailActor mailActor, CenterMailListAsk mailListAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        mailState.LastActiveMillis = nowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        PruneExpiredMails(mailState, nowMillis);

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
     功能：（Center.MailActor 邮箱内）串行标记单封或全部未领邮件为已读已领，登记脏刷盘并返回附件明细供 Game 侧发奖。
     */
    public async Task<CenterMailClaimAnswer> HandleMailClaimAsync(MailActor mailActor, CenterMailClaimAsk mailClaimAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        mailState.LastActiveMillis = nowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        PruneExpiredMails(mailState, nowMillis);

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

        // 3. 在内存中原子置为已读已领并记入脏集合，组装本次领取的附件汇总明细
        var response = new MailClaimResp { Code = ErrorCode.ErrOk };
        foreach (var dbMail in unclaimedMails)
        {
            dbMail.Claimed = true;
            dbMail.Read = true;
            mailState.DirtyUpsertIds.Add(dbMail.MailId);
            mailState.DirtyDeleteIds.Remove(dbMail.MailId);

            response.ClaimedIds.Add(dbMail.MailId);
            foreach (var attachmentDoc in dbMail.Attachments)
            {
                response.Rewards.Add(_mailProtoManager.BuildAttachmentProto(attachmentDoc));
            }
        }

        return new CenterMailClaimAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.MailActor 邮箱内）从内存态删除指定邮件或一键删除全部已领邮件，并登记异步批量删库。
     */
    public async Task<CenterMailDeleteAnswer> HandleMailDeleteAsync(MailActor mailActor, CenterMailDeleteAsk mailDeleteAsk)
    {
        // 1. 获取并懒加载当前角色 MailActor 内存态，清理已过期条目
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        mailState.LastActiveMillis = nowMillis;
        await EnsureLoadedAsync(mailActor.Id.RoleId, mailState, nowMillis);
        PruneExpiredMails(mailState, nowMillis);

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

        // 3. 从内存缓存移除并登记待异步删库集合
        foreach (var deletedMailId in deletedMailIds)
        {
            mailState.Mails.Remove(deletedMailId);
            mailState.DirtyUpsertIds.Remove(deletedMailId);
            mailState.DirtyDeleteIds.Add(deletedMailId);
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
     功能：（Center.MailActor 邮箱内）免查库直接写入新邮件至内存态、登记脏刷盘并向在线角色推送 MailNewPush。
     */
    public async Task<MailSendAnswer> HandleMailSendAsync(MailActor mailActor, MailSendAsk mailSendAsk)
    {
        // 1. 获取当前角色 MailActor 内存态（发件无需提前触发历史邮件查库）
        var mailState = mailActor.StateOrInsert(() => new MailActorState());
        var nowMillis = GameClock.Global.NowMillis;
        mailState.LastActiveMillis = nowMillis;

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

        // 3. 写入内存缓存、标记脏数据并向在线收件人实时推送新邮件红点
        mailState.Mails[mailId] = dbMail;
        mailState.DirtyUpsertIds.Add(mailId);
        mailState.DirtyDeleteIds.Remove(mailId);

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
     功能：（Center.MailService 周期任务 -> Center.MailActor）批量将脏邮件变更刷盘，并回收长期空闲的离线角色邮箱 Actor。
     */
    public async Task<MailFlushAnswer> HandleMailFlushAsync(MailActor mailActor, MailFlushAsk mailFlushAsk)
    {
        // 1. 未初始化状态直接返回
        if (!mailActor.HasState())
        {
            return new MailFlushAnswer { Ok = true };
        }

        // 2. 清理过期条目并将脏变更批量刷盘至 MongoDB
        var mailState = mailActor.MustState();
        var nowMillis = GameClock.Global.NowMillis;
        PruneExpiredMails(mailState, nowMillis);
        await FlushDirtyToDbAsync(mailActor.Id.RoleId, mailState);

        // 3. 若已无脏数据、玩家离线且超过空闲回收阈值，则关闭 Actor 释放内存
        if (!mailFlushAsk.Force
            && !mailState.HasPendingChanges
            && nowMillis - mailState.LastActiveMillis >= IdleEvictMillis
            && _playerMgrService.TryGetOnlineSnapshot(mailActor.Id.RoleId) is null)
        {
            mailActor.Close();
        }

        return new MailFlushAnswer { Ok = true };
    }

    /*
     功能：（Center 优雅停服 -> Center.MailActor）强制将全部残余脏邮件变更刷盘后关闭 Actor。
     */
    public async Task<MailShutdownAnswer> HandleMailShutdownAsync(MailActor mailActor, MailShutdownAsk mailShutdownAsk)
    {
        if (mailActor.HasState())
        {
            await FlushDirtyToDbAsync(mailActor.Id.RoleId, mailActor.MustState());
        }
        mailActor.Close();
        return new MailShutdownAnswer { Ok = true };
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
        // 1. 空字符串直接返回空附件列表
        var attachments = new List<MailAttachmentDoc>();
        if (string.IsNullOrWhiteSpace(attachmentsSpec))
        {
            return attachments;
        }

        // 2. 按逗号与冒号切分并校验道具 ID 与正数量后收集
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
