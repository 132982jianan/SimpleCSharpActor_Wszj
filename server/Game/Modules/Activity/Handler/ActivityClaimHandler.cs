using Common.Di;
using Game.ClientMessage;
using Game.Modules.Activity;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Activity.Handler;

/// <summary>活动奖励领取处理器</summary>
public sealed class ActivityClaimHandler : IPlayerRequestHandler<ActivityClaimReq>
{
    [Inject] private ActivityService _activityService = null!;

    public Task HandleAsync(PlayerActor playerActor, ActivityClaimReq activityClaimReq)
    {
        return _activityService.HandleActivityClaimAsync(playerActor, activityClaimReq);
    }
}
