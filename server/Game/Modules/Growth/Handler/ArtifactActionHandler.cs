using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>神器解锁升阶佩戴处理器</summary>
public sealed class ArtifactActionHandler : IPlayerRequestHandler<ArtifactActionReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, ArtifactActionReq artifactActionReq)
    {
        return _growthService.HandleArtifactActionAsync(playerActor, artifactActionReq);
    }
}