using Common.Di;
using Common.Service;
using Game.Modules.Activity.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Activity;

/*
 功能：运营活动对外唯一服务入口，统一将玩家活动领奖请求委托至 ActivityManager 编排。
 */
public sealed class ActivityService : IService
{
    [Inject] private ActivityManager _activityManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）领取每日签到、七日目标、活跃度或战令运营活动奖励。
     */
    public Task HandleActivityClaimAsync(PlayerActor playerActor, ActivityClaimReq activityClaimReq)
    {
        return _activityManager.HandleActivityClaimAsync(playerActor, activityClaimReq);
    }
}
