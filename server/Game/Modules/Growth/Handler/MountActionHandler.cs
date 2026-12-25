using Common.Di;
using Game.ClientMessage;
using Game.Modules.Growth;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Growth.Handler;

/// <summary>坐骑骑乘进阶幻化处理器</summary>
public sealed class MountActionHandler : IPlayerRequestHandler<MountActionReq>
{
    [Inject] private GrowthService _growthService = null!;

    public Task HandleAsync(PlayerActor playerActor, MountActionReq mountActionReq)
    {
        return _growthService.HandleMountActionAsync(playerActor, mountActionReq);
    }
}