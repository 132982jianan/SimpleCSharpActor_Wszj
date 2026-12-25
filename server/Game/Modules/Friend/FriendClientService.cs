using Common.Di;
using Common.Service;
using Game.Modules.Friend.Manager;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Friend;

/*
 功能：Game 侧好友对外唯一服务入口，统一将玩家好友列表与关系操作请求委托至 FriendClientManager 转发 Center.FriendMgrActor 处理。
 */
public sealed class FriendClientService : IService
{
    [Inject] private FriendClientManager _friendClientManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.FriendMgrActor）查询好友、申请与黑名单列表。
     */
    public Task HandleFriendListAsync(PlayerActor playerActor, FriendListReq friendListReq)
    {
        return _friendClientManager.HandleFriendListAsync(playerActor, friendListReq);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.FriendMgrActor）执行添加、同意、删除、拉黑或赠礼等好友操作。
     */
    public Task HandleFriendActionAsync(PlayerActor playerActor, FriendActionReq friendActionReq)
    {
        return _friendClientManager.HandleFriendActionAsync(playerActor, friendActionReq);
    }
}
