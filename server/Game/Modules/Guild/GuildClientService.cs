using Common.Di;
using Common.Service;
using Game.Modules.Guild.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Guild;

/*
 功能：Game 侧公会对外唯一服务入口，统一将玩家公会请求委托至 GuildClientManager 编排。
 */
public sealed class GuildClientService : IService
{
    [Inject] private GuildClientManager _guildClientManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）查询公会列表与本公会信息。
     */
    public Task HandleGuildListAsync(PlayerActor playerActor, GuildListReq req)
    {
        return _guildClientManager.HandleGuildListAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）预扣金币并调用 Center 创建公会，失败时原路退还。
     */
    public Task HandleGuildCreateAsync(PlayerActor playerActor, GuildCreateReq req)
    {
        return _guildClientManager.HandleGuildCreateAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）申请或加入指定公会并同步本地公会归属。
     */
    public Task HandleGuildJoinAsync(PlayerActor playerActor, GuildJoinReq req)
    {
        return _guildClientManager.HandleGuildJoinAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）退出当前所在公会并清空本地公会归属。
     */
    public Task HandleGuildLeaveAsync(PlayerActor playerActor, GuildLeaveReq req)
    {
        return _guildClientManager.HandleGuildLeaveAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）转发公会成员与公告等管理操作至 Center。
     */
    public Task HandleGuildManageAsync(PlayerActor playerActor, GuildManageReq req)
    {
        return _guildClientManager.HandleGuildManageAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）校验每日捐献次数并预扣货币后执行公会捐献，失败时原路退还。
     */
    public Task HandleGuildDonateAsync(PlayerActor playerActor, GuildDonateReq req)
    {
        return _guildClientManager.HandleGuildDonateAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）请求 Center 升级公会科技。
     */
    public Task HandleGuildTechUpgradeAsync(PlayerActor playerActor, GuildTechUpgradeReq req)
    {
        return _guildClientManager.HandleGuildTechUpgradeAsync(playerActor, req);
    }
}
