using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>公会每日捐献处理器</summary>
public sealed class GuildDonateHandler : IPlayerRequestHandler<GuildDonateReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildDonateReq guildDonateReq)
    {
        return _guildClientService.HandleGuildDonateAsync(playerActor, guildDonateReq);
    }
}