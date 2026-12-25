using Common.Di;
using Game.ClientMessage;
using Game.Modules.Mail;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Mail.Handler;

/// <summary>领取邮件附件处理器</summary>
public sealed class MailClaimHandler : IPlayerRequestHandler<MailClaimReq>
{
    [Inject] private MailClientService _mailClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailClaimReq mailClaimReq)
    {
        return _mailClientService.HandleMailClaimAsync(playerActor, mailClaimReq);
    }
}
