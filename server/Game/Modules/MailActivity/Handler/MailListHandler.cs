using Common.Di;
using Game.ClientMessage;
using Game.Modules.MailActivity;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.MailActivity.Handler;

/// <summary>邮件列表查询处理器</summary>
public sealed class MailListHandler : IPlayerRequestHandler<MailListReq>
{
    [Inject] private MailActivityService _mailActivityService = null!;

    public Task HandleAsync(PlayerActor playerActor, MailListReq mailListReq)
    {
        return _mailActivityService.HandleMailListAsync(playerActor, mailListReq);
    }
}