using Common.Di;
using Common.Service;
using Game.Modules.Gm.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Gm;

/*
 功能：分类 GM 指令对外唯一服务入口，统一将 GM 目录查询与指令执行请求委托至 GmManager 处理。
 */
public sealed class GmService : IService
{
    [Inject] private GmManager _gmManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）下发服务端支持的分类 GM 指令清单。
     */
    public Task HandleGmListAsync(PlayerActor playerActor, GmListReq req)
    {
        return _gmManager.HandleGmListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 / 可选 -> Game.MapActor / Center.CrossMapRouteActor）解析并执行玩家提交的 GM 调试指令。
     */
    public Task HandleGmCommandAsync(PlayerActor playerActor, GmCommandReq req)
    {
        return _gmManager.HandleGmCommandAsync(playerActor, req);
    }
}
