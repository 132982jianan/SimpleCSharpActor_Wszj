using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>装备精炼升阶处理器</summary>
public sealed class EquipRefineHandler : IPlayerRequestHandler<EquipRefineReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, EquipRefineReq equipRefineReq)
    {
        return _bagEquipService.HandleEquipRefineAsync(playerActor, equipRefineReq);
    }
}