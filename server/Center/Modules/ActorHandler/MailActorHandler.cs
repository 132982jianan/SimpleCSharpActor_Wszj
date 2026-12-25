using Center.Modules.Mail;
using Center.Modules.Mail.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>MailActor 邮箱消息绑定器（按 RoleId 分片隔离，全内存缓存 + 异步批量落库）</summary>
public sealed class MailActorHandler : IActorHandler
{
    [Inject] private MailService _mailService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<MailActor, MailActorId, MailActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.MailActor）查询角色最近 50 封有效邮件列表。
        actorGroup.ProtoRequestSpawn<CenterMailListAsk, CenterMailListAnswer>((mailActor, mailListAsk, _) => _mailService.HandleMailListAsync(mailActor, mailListAsk));

        //功能：（Game.PlayerActor -> Center.MailActor）串行标记单封或全部未领邮件附件并返回奖励明细。
        actorGroup.ProtoRequestSpawn<CenterMailClaimAsk, CenterMailClaimAnswer>((mailActor, mailClaimAsk, _) => _mailService.HandleMailClaimAsync(mailActor, mailClaimAsk));

        //功能：（Game.PlayerActor -> Center.MailActor）删除指定邮件或一键清理已领取邮件。
        actorGroup.ProtoRequestSpawn<CenterMailDeleteAsk, CenterMailDeleteAnswer>((mailActor, mailDeleteAsk, _) => _mailService.HandleMailDeleteAsync(mailActor, mailDeleteAsk));

        /*******************非玩家请求*******************/

        //功能：（Center 各业务领域/运维后台 -> Center.MailActor）写入新邮件至内存态并向在线收件人推送新邮件通知。
        actorGroup.ProtoRequestSpawn<MailSendAsk, MailSendAnswer>((mailActor, mailSendAsk, _) => _mailService.HandleMailSendAsync(mailActor, mailSendAsk));

        //功能：（Center.MailService 定时任务 -> Center.MailActor）将脏邮件变更批量刷盘并回收长期空闲离线邮箱。
        actorGroup.ProtoRequest<MailFlushAsk, MailFlushAnswer>(_mailService.HandleMailFlushAsync);

        //功能：（Center.MailService 优雅停服 -> Center.MailActor）强制刷盘全部脏邮件并关闭 Actor。
        actorGroup.ProtoRequest<MailShutdownAsk, MailShutdownAnswer>(_mailService.HandleMailShutdownAsync);
    }
}
