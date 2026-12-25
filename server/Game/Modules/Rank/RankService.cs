using Common.Di;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.Rank.Manager;
using Proto;

namespace Game.Modules.Rank;

/*
 功能：多维排行榜对外唯一服务入口，统一将排行榜查询请求委托至 RankManager 处理。
 */
public sealed class RankService : IService
{
    [Inject] private RankManager _rankManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Redis）查询指定类型的本服或跨服排行榜前 N 名及自身排名。
     */
    public Task HandleRankListAsync(PlayerActor playerActor, RankListReq req)
    {
        return _rankManager.HandleRankListAsync(playerActor, req);
    }
}
