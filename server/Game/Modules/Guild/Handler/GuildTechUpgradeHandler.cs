using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>公会科技升级处理器</summary>
public sealed class GuildTechUpgradeHandler : IPlayerRequestHandler<GuildTechUpgradeReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildTechUpgradeReq guildTechUpgradeReq)
    {
        return _guildClientService.HandleGuildTechUpgradeAsync(playerActor, guildTechUpgradeReq);
    }
}