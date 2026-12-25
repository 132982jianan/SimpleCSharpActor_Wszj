using Common.Di;
using Game.ClientMessage;
using Game.Modules.Mail;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Mail.Handler;

/// <summary>邮件列表查询处理器</summary>
public sealed class MailListHandler : IPlayerRequestHandler<MailListReq>
{
    [Inject] private MailClientService _mailClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailListReq mailListReq)
    {
        return _mailClientService.HandleMailListAsync(playerActor, mailListReq);
    }
}
