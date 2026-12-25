using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>成就领奖处理器</summary>
public sealed class AchievementClaimHandler : IPlayerRequestHandler<AchievementClaimReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, AchievementClaimReq achievementClaimReq)
    {
        return _growthService.HandleAchievementClaimAsync(playerActor, achievementClaimReq);
    }
}