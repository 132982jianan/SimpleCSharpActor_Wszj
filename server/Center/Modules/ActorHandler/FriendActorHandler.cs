using Center.Modules.Friend;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Di;
using Common.Service;
using Rpc;

namespace Center.Modules.ActorHandler;

/// <summary>FriendActor 邮箱消息绑定器（内存缓存 + 周期批量刷盘）</summary>
public sealed class FriendActorHandler : IActorHandler
{
    [Inject] private FriendService _friendService = null!;

    public void RegisterHandlers(ActorManager actorManager)
    {
        var actorGroup = actorManager.Serve<FriendActor, FriendActorId, FriendActorState>();

        /*******************玩家请求*******************/

        //功能：（Game.PlayerActor -> Center.FriendActor）查询角色好友、申请与黑名单列表。
        actorGroup.ProtoRequestSpawn<CenterFriendListAsk, CenterFriendListAnswer>((friendActor, friendListAsk, _) => _friendService.HandleFriendListAsync(friendActor, friendListAsk));

        //功能：（Game.PlayerActor -> Center.FriendActor）原子执行申请/同意/拒绝/删友/拉黑/解除拉黑/赠礼操作。
        actorGroup.ProtoRequestSpawn<CenterFriendActionAsk, CenterFriendActionAnswer>((friendActor, friendActionAsk, _) => _friendService.HandleFriendActionAsync(friendActor, friendActionAsk));

        /*******************非玩家请求*******************/

        //功能：（Center.FriendService 定时任务 -> Center.FriendActor）将脏好友文档批量异步刷盘。
        actorGroup.ProtoRequest<FriendFlushAsk, FriendFlushAnswer>(_friendService.HandleFriendFlushAsync);

        //功能：（Center.FriendService 优雅停服 -> Center.FriendActor）强制刷盘全部脏好友文档并关闭 Actor。
        actorGroup.ProtoRequest<FriendShutdownAsk, FriendShutdownAnswer>(_friendService.HandleFriendShutdownAsync);
    }
}
