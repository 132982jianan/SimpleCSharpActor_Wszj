using Common.Di;
using Game.ClientMessage;
using Game.Modules.Gm;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Gm.Handler;

/// <summary>执行 GM 调试指令处理器</summary>
public sealed class GmCommandHandler : IPlayerRequestHandler<GmCommandReq>
{
    [Inject] private GmService _gmService = null!;

    public Task HandleAsync(PlayerActor playerActor, GmCommandReq gmCommandReq)
    {
        return _gmService.HandleGmCommandAsync(playerActor, gmCommandReq);
    }
}