using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>丢弃道具至地面处理器</summary>
public sealed class BagDropItemHandler : IPlayerRequestHandler<BagDropItemReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, BagDropItemReq bagDropItemReq)
    {
        return _bagEquipService.HandleBagDropItemAsync(playerActor, bagDropItemReq);
    }
}