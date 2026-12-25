using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>创建公会处理器</summary>
public sealed class GuildCreateHandler : IPlayerRequestHandler<GuildCreateReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildCreateReq guildCreateReq)
    {
        return _guildClientService.HandleGuildCreateAsync(playerActor, guildCreateReq);
    }
}