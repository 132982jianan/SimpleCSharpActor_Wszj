using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>穿戴或卸下装备处理器</summary>
public sealed class EquipWearHandler : IPlayerRequestHandler<EquipWearReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, EquipWearReq equipWearReq)
    {
        return _bagEquipService.HandleEquipWearAsync(playerActor, equipWearReq);
    }
}