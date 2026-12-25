using Common.Di;
using Game.ClientMessage;
using Game.Modules.MailActivity;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.MailActivity.Handler;

/// <summary>领取邮件附件处理器</summary>
public sealed class MailClaimHandler : IPlayerRequestHandler<MailClaimReq>
{
    [Inject] private MailActivityService _mailActivityService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailClaimReq mailClaimReq)
    {
        return _mailActivityService.HandleMailClaimAsync(playerActor, mailClaimReq);
    }
}