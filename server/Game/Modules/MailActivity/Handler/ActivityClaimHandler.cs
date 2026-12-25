using Common.Di;
using Game.ClientMessage;
using Game.Modules.MailActivity;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.MailActivity.Handler;

/// <summary>活动奖励领取处理器</summary>
public sealed class ActivityClaimHandler : IPlayerRequestHandler<ActivityClaimReq>
{
    [Inject] private MailActivityService _mailActivityService = null!;

    public Task HandleAsync(PlayerActor playerActor, ActivityClaimReq activityClaimReq)
    {
        return _mailActivityService.HandleActivityClaimAsync(playerActor, activityClaimReq);
    }
}