using Common.Di;
using Common.Service;
using Game.Modules.MailActivity.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.MailActivity;

/*
 功能：邮件与运营活动对外唯一服务入口，统一将玩家邮件与活动领奖请求委托至 MailActivityManager 编排。
 */
public sealed class MailActivityService : IService
{
    [Inject] private MailActivityManager _mailActivityManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）拉取角色未过期的邮件列表。
     */
    public Task HandleMailListAsync(PlayerActor playerActor, MailListReq req)
    {
        return _mailActivityManager.HandleMailListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）原子标记并领取单封或全部未领邮件附件。
     */
    public Task HandleMailClaimAsync(PlayerActor playerActor, MailClaimReq req)
    {
        return _mailActivityManager.HandleMailClaimAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）删除单封指定邮件或一键清理已领取邮件。
     */
    public Task HandleMailDeleteAsync(PlayerActor playerActor, MailDeleteReq req)
    {
        return _mailActivityManager.HandleMailDeleteAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）领取每日签到、七日目标、活跃度或战令运营活动奖励。
     */
    public Task HandleActivityClaimAsync(PlayerActor playerActor, ActivityClaimReq req)
    {
        return _mailActivityManager.HandleActivityClaimAsync(playerActor, req);
    }
}
