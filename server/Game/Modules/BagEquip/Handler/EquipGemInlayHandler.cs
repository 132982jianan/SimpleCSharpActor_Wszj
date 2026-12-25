using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>装备宝石镶嵌处理器</summary>
public sealed class EquipGemInlayHandler : IPlayerRequestHandler<EquipGemInlayReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, EquipGemInlayReq equipGemInlayReq)
    {
        return _bagEquipService.HandleEquipGemInlayAsync(playerActor, equipGemInlayReq);
    }
}