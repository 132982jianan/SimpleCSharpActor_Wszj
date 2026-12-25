using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>退出或解散公会处理器</summary>
public sealed class GuildLeaveHandler : IPlayerRequestHandler<GuildLeaveReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildLeaveReq guildLeaveReq)
    {
        return _guildClientService.HandleGuildLeaveAsync(playerActor, guildLeaveReq);
    }
}