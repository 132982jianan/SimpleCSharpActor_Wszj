using Common.Di;
using Common.Service;
using Game.Modules.Mail.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Mail;

/*
 功能：Game 侧邮件对外唯一服务入口，统一将玩家邮件查/领/删请求委托至 MailClientManager 转发 Center.MailActor 处理。
 */
public sealed class MailClientService : IService
{
    [Inject] private MailClientManager _mailClientManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）拉取角色未过期的邮件列表。
     */
    public Task HandleMailListAsync(PlayerActor playerActor, MailListReq mailListReq)
    {
        return _mailClientManager.HandleMailListAsync(playerActor, mailListReq);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）领取单封或全部未领邮件附件。
     */
    public Task HandleMailClaimAsync(PlayerActor playerActor, MailClaimReq mailClaimReq)
    {
        return _mailClientManager.HandleMailClaimAsync(playerActor, mailClaimReq);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）删除单封指定邮件或一键清理已领取邮件。
     */
    public Task HandleMailDeleteAsync(PlayerActor playerActor, MailDeleteReq mailDeleteReq)
    {
        return _mailClientManager.HandleMailDeleteAsync(playerActor, mailDeleteReq);
    }
}
