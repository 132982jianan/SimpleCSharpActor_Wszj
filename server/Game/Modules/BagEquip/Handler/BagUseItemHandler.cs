using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>使用消耗品处理器</summary>
public sealed class BagUseItemHandler : IPlayerRequestHandler<BagUseItemReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, BagUseItemReq bagUseItemReq)
    {
        return _bagEquipService.HandleBagUseItemAsync(playerActor, bagUseItemReq);
    }
}