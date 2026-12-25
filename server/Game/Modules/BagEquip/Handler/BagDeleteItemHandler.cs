using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>销毁背包道具处理器</summary>
public sealed class BagDeleteItemHandler : IPlayerRequestHandler<BagDeleteItemReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, BagDeleteItemReq bagDeleteItemReq)
    {
        return _bagEquipService.HandleBagDeleteItemAsync(playerActor, bagDeleteItemReq);
    }
}