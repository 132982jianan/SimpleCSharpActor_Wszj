using Common.Di;
using Game.ClientMessage;
using Game.Modules.Guild;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild.Handler;

/// <summary>公会管理操作处理器</summary>
public sealed class GuildManageHandler : IPlayerRequestHandler<GuildManageReq>
{
    [Inject] private GuildClientService _guildClientService = null!;

    public Task HandleAsync(PlayerActor playerActor, GuildManageReq guildManageReq)
    {
        return _guildClientService.HandleGuildManageAsync(playerActor, guildManageReq);
    }
}