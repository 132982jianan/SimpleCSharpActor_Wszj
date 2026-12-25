using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>申请加入公会处理器</summary>
public sealed class GuildJoinHandler : IPlayerRequestHandler<GuildJoinReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildJoinReq guildJoinReq)
    {
        return _guildClientService.HandleGuildJoinAsync(playerActor, guildJoinReq);
    }
}