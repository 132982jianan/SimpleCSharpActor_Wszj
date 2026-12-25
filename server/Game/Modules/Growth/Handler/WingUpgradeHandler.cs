using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>翅膀进阶升星处理器</summary>
public sealed class WingUpgradeHandler : IPlayerRequestHandler<WingUpgradeReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, WingUpgradeReq wingUpgradeReq)
    {
        return _growthService.HandleWingUpgradeAsync(playerActor, wingUpgradeReq);
    }
}