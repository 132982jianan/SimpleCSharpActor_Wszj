using Common.Di;
using Game.ClientMessage;
using Game.Modules.Gm;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Gm.Handler;

/// <summary>分类 GM 指令列表查询处理器</summary>
public sealed class GmListHandler : IPlayerRequestHandler<GmListReq>
{
    [Inject] private GmService _gmService = null!;

    public Task HandleAsync(PlayerActor playerActor, GmListReq gmListReq)
    {
        return _gmService.HandleGmListAsync(playerActor, gmListReq);
    }
}