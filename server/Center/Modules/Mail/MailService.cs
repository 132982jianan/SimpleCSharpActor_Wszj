using Center.Modules.Mail.Actor;
using Center.Modules.Mail.Manager;
using Common.Actor;
using Common.Db.Model;
using Common.Di;
using Common.Service;
using Common.Time;
using Proto;
using Rpc;

namespace Center.Modules.Mail;

/*
 功能：Center 邮件领域对外唯一服务入口，负责向按 RoleId 分片的 MailActor 投递查/领/删/发消息、驱动周期性异步刷盘与优雅停服排空。
 */
public sealed class MailService : IService
{
    private const int FlushIntervalSeconds = 10;
    private const long DefaultExpireDurationMillis = 30L * 86_400_000L;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private MailManager _mailManager = null!;

    private CancellationTokenSource? _flushTimerCancellationSource;

    /*
     功能：（CenterStart -> Center.MailService -> Center.MailActor）启动周期性脏邮件批量刷盘与空闲邮箱回收定时任务。
     */
    public Task OnAfterInitAsync()
    {
        // 1. 初始化周期刷盘后台任务取消令牌源
        _flushTimerCancellationSource = new CancellationTokenSource();
        var cancellationToken = _flushTimerCancellationSource.Token;

        // 2. 每 10 秒向所有活跃 MailActor 广播异步刷盘与空闲回收消息
        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(FlushIntervalSeconds), cancellationToken);
                    _actorManager.BroadcastProto<MailActorId, MailActorState, MailFlushAsk>(
                        new MailFlushAsk { Force = false });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /*
     功能：（CenterStart -> Center.MailService -> Center.MailActor）优雅停服时取消周期定时任务并强制排空所有活跃 MailActor 的脏数据。
     */
    public async Task OnShutdownAsync()
    {
        _flushTimerCancellationSource?.Cancel();
        await _actorManager.FinalizeProtoAsync<MailActorId, MailActorState, MailShutdownAsk>(new MailShutdownAsk());
    }

    /*
     功能：（CenterRpcImpl -> Center.MailActor）向目标角色 MailActor 发起查询邮件列表 CallProtoAsync 请求。
     */
    public async Task<CenterMailListAnswer> MailListAsync(CenterMailListAsk mailListAsk)
    {
        var answer = await _actorManager.CallProtoAsync<MailActorId, MailActorState, CenterMailListAsk, CenterMailListAnswer>(
            new MailActorId(mailListAsk.RoleId),
            mailListAsk);
        return answer ?? new CenterMailListAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "邮件服务繁忙"
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.MailActor）向目标角色 MailActor 发起领取邮件附件 CallProtoAsync 请求。
     */
    public async Task<CenterMailClaimAnswer> MailClaimAsync(CenterMailClaimAsk mailClaimAsk)
    {
        var answer = await _actorManager.CallProtoAsync<MailActorId, MailActorState, CenterMailClaimAsk, CenterMailClaimAnswer>(
            new MailActorId(mailClaimAsk.RoleId),
            mailClaimAsk);
        return answer ?? new CenterMailClaimAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "邮件服务繁忙"
        };
    }

    /*
     功能：（CenterRpcImpl -> Center.MailActor）向目标角色 MailActor 发起删除邮件 CallProtoAsync 请求。
     */
    public async Task<CenterMailDeleteAnswer> MailDeleteAsync(CenterMailDeleteAsk mailDeleteAsk)
    {
        var answer = await _actorManager.CallProtoAsync<MailActorId, MailActorState, CenterMailDeleteAsk, CenterMailDeleteAnswer>(
            new MailActorId(mailDeleteAsk.RoleId),
            mailDeleteAsk);
        return answer ?? new CenterMailDeleteAnswer
        {
            Ok = false,
            ErrorCode = (int)ErrorCode.ErrServerBusy,
            Message = "邮件服务繁忙"
        };
    }

    /*
     功能：（Center 各业务领域 -> Center.MailActor）向指定收件人 MailActor 发送带附件邮件（写入内存并实时推送在线红点）。
     */
    public async Task<long> SendMailAsync(
        long receiverRoleId,
        int sectorId,
        string title,
        string content,
        string senderName,
        IReadOnlyList<MailAttachmentDoc>? attachments = null)
    {
        // 1. 组装发件内部消息与默认 30 天过期时间
        var nowMillis = GameClock.Global.NowMillis;
        var mailSendAsk = new MailSendAsk
        {
            ReceiverRoleId = receiverRoleId,
            SectorId = sectorId,
            Title = title,
            Content = content,
            SenderName = senderName,
            SendTime = nowMillis,
            ExpireAt = nowMillis + DefaultExpireDurationMillis
        };
        if (attachments is not null)
        {
            foreach (var attachmentDoc in attachments)
            {
                mailSendAsk.Attachments.Add(new IntPair
                {
                    Key = attachmentDoc.ItemId,
                    Value = attachmentDoc.Count
                });
            }
        }

        // 2. 投递至收件人专属 MailActor 邮箱并等待入箱确认
        var answer = await _actorManager.CallProtoAsync<MailActorId, MailActorState, MailSendAsk, MailSendAnswer>(
            new MailActorId(receiverRoleId),
            mailSendAsk);
        return answer is { Ok: true } ? answer.MailId : 0L;
    }

    /*
     功能：（Daemon -> Center.DaemonRpcImpl -> Center.MailService -> Center.MailActor）受理运维后台单发或群发补偿邮件请求。
     */
    public async Task<(bool Ok, string Message)> HandleOpsMailAsync(DaemonOpsMailAsk opsMailAsk)
    {
        // 1. 解析附件配置并筛选目标收件人角色 ID 列表
        var attachments = _mailManager.ParseAttachments(opsMailAsk.AttachmentsSpec);
        var receiverRoleIds = await _mailManager.ResolveOpsMailReceiverRoleIdsAsync(opsMailAsk);

        // 2. 逐一路由至各收件人专属 MailActor 内存入箱并实时推送
        foreach (var receiverRoleId in receiverRoleIds)
        {
            await SendMailAsync(
                receiverRoleId,
                opsMailAsk.SectorId,
                opsMailAsk.Title,
                opsMailAsk.Content,
                "官方运维中心",
                attachments);
        }

        return (true, $"已成功发送运维邮件给 {receiverRoleIds.Count} 名角色");
    }

    /*
     功能：（Center.MailActor 邮箱内）受理邮件列表查询消息，委托 MailManager 从内存缓存读取最近有效邮件。
     */
    public Task<CenterMailListAnswer> HandleMailListAsync(MailActor mailActor, CenterMailListAsk mailListAsk)
    {
        return _mailManager.HandleMailListAsync(mailActor, mailListAsk);
    }

    /*
     功能：（Center.MailActor 邮箱内）受理邮件附件领取消息，委托 MailManager 串行标记已领并回传附件明细。
     */
    public Task<CenterMailClaimAnswer> HandleMailClaimAsync(MailActor mailActor, CenterMailClaimAsk mailClaimAsk)
    {
        return _mailManager.HandleMailClaimAsync(mailActor, mailClaimAsk);
    }

    /*
     功能：（Center.MailActor 邮箱内）受理邮件删除消息，委托 MailManager 从内存移除并登记异步删库。
     */
    public Task<CenterMailDeleteAnswer> HandleMailDeleteAsync(MailActor mailActor, CenterMailDeleteAsk mailDeleteAsk)
    {
        return _mailManager.HandleMailDeleteAsync(mailActor, mailDeleteAsk);
    }

    /*
     功能：（Center.MailActor 邮箱内）受理系统/拍卖/运维发件消息，委托 MailManager 免查库入箱并推送红点。
     */
    public Task<MailSendAnswer> HandleMailSendAsync(MailActor mailActor, MailSendAsk mailSendAsk)
    {
        return _mailManager.HandleMailSendAsync(mailActor, mailSendAsk);
    }

    /*
     功能：（Center.MailActor 邮箱内）受理周期性刷盘消息，委托 MailManager 批量落库脏数据并回收空闲邮箱。
     */
    public Task<MailFlushAnswer> HandleMailFlushAsync(MailActor mailActor, MailFlushAsk mailFlushAsk)
    {
        return _mailManager.HandleMailFlushAsync(mailActor, mailFlushAsk);
    }

    /*
     功能：（Center.MailActor 邮箱内）受理优雅停服消息，委托 MailManager 强制落库后关闭 Actor。
     */
    public Task<MailShutdownAnswer> HandleMailShutdownAsync(MailActor mailActor, MailShutdownAsk mailShutdownAsk)
    {
        return _mailManager.HandleMailShutdownAsync(mailActor, mailShutdownAsk);
    }
}
