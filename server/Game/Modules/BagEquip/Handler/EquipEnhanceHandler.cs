using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>装备部位强化处理器</summary>
public sealed class EquipEnhanceHandler : IPlayerRequestHandler<EquipEnhanceReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, EquipEnhanceReq equipEnhanceReq)
    {
        return _bagEquipService.HandleEquipEnhanceAsync(playerActor, equipEnhanceReq);
    }
}