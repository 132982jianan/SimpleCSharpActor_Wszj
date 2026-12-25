using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>背包整理处理器</summary>
public sealed class BagSortHandler : IPlayerRequestHandler<BagSortReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, BagSortReq bagSortReq)
    {
        return _bagEquipService.HandleBagSortAsync(playerActor, bagSortReq);
    }
}