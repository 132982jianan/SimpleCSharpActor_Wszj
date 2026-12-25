using Common.Di;
using Game.ClientMessage;
using Game.Modules.BagEquip;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.BagEquip.Handler;

/// <summary>装备分解回收处理器</summary>
public sealed class EquipDecomposeHandler : IPlayerRequestHandler<EquipDecomposeReq>
{
    [Inject] private BagEquipService _bagEquipService = null!;

    public Task HandleAsync(PlayerActor playerActor, EquipDecomposeReq equipDecomposeReq)
    {
        return _bagEquipService.HandleEquipDecomposeAsync(playerActor, equipDecomposeReq);
    }
}