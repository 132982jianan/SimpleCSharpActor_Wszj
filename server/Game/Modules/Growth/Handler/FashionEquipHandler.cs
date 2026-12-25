using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>时装幻化处理器</summary>
public sealed class FashionEquipHandler : IPlayerRequestHandler<FashionEquipReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, FashionEquipReq fashionEquipReq)
    {
        return _growthService.HandleFashionEquipAsync(playerActor, fashionEquipReq);
    }
}