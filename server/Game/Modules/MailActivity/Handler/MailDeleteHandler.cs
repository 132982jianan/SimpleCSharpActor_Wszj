using Common.Di;
using Game.ClientMessage;
using Game.Modules.MailActivity;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.MailActivity.Handler;

/// <summary>删除邮件处理器</summary>
public sealed class MailDeleteHandler : IPlayerRequestHandler<MailDeleteReq>
{
    [Inject] private MailActivityService _mailActivityService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailDeleteReq mailDeleteReq)
    {
        return _mailActivityService.HandleMailDeleteAsync(playerActor, mailDeleteReq);
    }
}