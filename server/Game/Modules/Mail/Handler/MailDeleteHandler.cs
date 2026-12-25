using Common.Di;
using Game.ClientMessage;
using Game.Modules.Mail;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Mail.Handler;

/// <summary>删除邮件处理器</summary>
public sealed class MailDeleteHandler : IPlayerRequestHandler<MailDeleteReq>
{
    [Inject] private MailClientService _mailClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailDeleteReq mailDeleteReq)
    {
        return _mailClientService.HandleMailDeleteAsync(playerActor, mailDeleteReq);
    }
}
