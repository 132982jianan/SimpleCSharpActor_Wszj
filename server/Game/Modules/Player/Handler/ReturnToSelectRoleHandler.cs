using Common.Di;
using Game.ClientMessage;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Player.Handler;

/// <summary>退回选角界面处理器</summary>
public sealed class ReturnToSelectRoleHandler : IPlayerRequestHandler<ReturnToSelectRoleReq>
{
    [Inject] private PlayerService _playerService = null!;

    public Task HandleAsync(PlayerActor playerActor, ReturnToSelectRoleReq returnToSelectRoleReq)
    {
        return _playerService.HandleReturnToSelectRoleAsync(playerActor, returnToSelectRoleReq);
    }
}
