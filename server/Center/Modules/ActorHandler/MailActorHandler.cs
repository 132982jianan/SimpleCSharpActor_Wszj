using Center.Modules.Mail;
using Center.Modules.Mail.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>MailActor 邮箱消息绑定器（按 RoleId 分片隔离，查询走内存，变更先改内存再落库）</summary>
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

        //功能：（Center 各业务领域/运维后台 -> Center.MailActor）写入新邮件至内存态并落库，同时向在线收件人推送新邮件通知。
        actorGroup.ProtoRequestSpawn<MailSendAsk, MailSendAnswer>((mailActor, mailSendAsk, _) => _mailService.HandleMailSendAsync(mailActor, mailSendAsk));
    }
}
