using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>宠物激活出战升级处理器</summary>
public sealed class PetActionHandler : IPlayerRequestHandler<PetActionReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, PetActionReq petActionReq)
    {
        return _growthService.HandlePetActionAsync(playerActor, petActionReq);
    }
}