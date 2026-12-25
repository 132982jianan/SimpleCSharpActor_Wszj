using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>查询公会列表处理器</summary>
public sealed class GuildListHandler : IPlayerRequestHandler<GuildListReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildListReq guildListReq)
    {
        return _guildClientService.HandleGuildListAsync(playerActor, guildListReq);
    }
}