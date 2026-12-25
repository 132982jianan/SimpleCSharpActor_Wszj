using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>称号佩戴隐藏处理器</summary>
public sealed class TitleEquipHandler : IPlayerRequestHandler<TitleEquipReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, TitleEquipReq titleEquipReq)
    {
        return _growthService.HandleTitleEquipAsync(playerActor, titleEquipReq);
    }
}