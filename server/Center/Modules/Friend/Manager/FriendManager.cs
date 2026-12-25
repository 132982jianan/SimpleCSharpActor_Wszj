using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Friend.Actor;
using Common.Actor;
using Common.Db;
using Common.Di;
using Common.Mongo;
using Proto;
using Rpc;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 好友与黑名单两层核心管理器：
 1. FriendActor(RoleId) 独占持有自身 DbFriend，高并发直连处理查询列表、送礼加好感、解除拉黑；
 2. FriendMgrActor(单例) 串行校验双方好友数量上限与拉黑条件，通过单向 DAG 调用双方 FriendActor 提交落库，杜绝并发超上限与死锁。
 */
public sealed class FriendManager
{
    private const int MaxFriends = 100;

    [Inject] private ActorManager _actorManager = null!;
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private FriendProtoManager _friendProtoManager = null!;

    /*
     功能：（Center.FriendActor 邮箱内）获取或初始化当前角色的独占好友状态：未初始化时按 RoleId 从库加载或新建 DbFriend。
     */
    private static async Task<FriendActorState> EnsureFriendStateAsync(FriendActor friendActor)
    {
        if (friendActor.State is { } existingState)
        {
            return existingState;
        }

        var roleId = friendActor.Id.RoleId;
        var persistedDoc = await GameDb.Global.DbFriend.FindByIdAsync(roleId);
        if (persistedDoc is null)
        {
            persistedDoc = new DbFriend { RoleId = roleId };
            await GameDb.Global.DbFriend.InsertAsync(persistedDoc);
        }

        var friendState = new FriendActorState { FriendDoc = persistedDoc };
        friendActor.SetState(friendState);
        return friendState;
    }

    /*
     功能：（Center.FriendActor 邮箱内）高并发读取当前角色的好友、申请、黑名单与推荐好友列表。
     */
    public async Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        // 1. 获取或懒加载当前角色自己的 FriendActor 内存态
        var friendState = await EnsureFriendStateAsync(friendActor);
        var dbFriend = friendState.FriendDoc;
        var myRoleId = friendActor.Id.RoleId;

        // 2. 收集待展示角色 ID 并批量从统一玩家缓存并发拉取摘要
        var friendRoleIds = new List<(long RoleId, int Intimacy)>(dbFriend.Friends.Count);
        var allTargetIds = new List<long>(dbFriend.Friends.Count + dbFriend.Requests.Count + dbFriend.Blacklist.Count);
        foreach (var friendPair in dbFriend.Friends)
        {
            if (long.TryParse(friendPair.Key, out var friendRoleId))
            {
                friendRoleIds.Add((friendRoleId, friendPair.Value));
                allTargetIds.Add(friendRoleId);
            }
        }
        allTargetIds.AddRange(dbFriend.Requests);
        allTargetIds.AddRange(dbFriend.Blacklist);

        var playerInfoMap = await _playerMgrService.GetPlayerInfosAsync(allTargetIds);

        // 3. 组装好友、申请与黑名单列表
        var response = new FriendListResp { Code = ErrorCode.ErrOk };
        foreach (var (friendRoleId, intimacy) in friendRoleIds)
        {
            playerInfoMap.TryGetValue(friendRoleId, out var playerInfo);
            response.Friends.Add(_friendProtoManager.BuildFriendEntry(friendRoleId, intimacy, playerInfo));
        }
        foreach (var requestRoleId in dbFriend.Requests)
        {
            playerInfoMap.TryGetValue(requestRoleId, out var playerInfo);
            response.Requests.Add(_friendProtoManager.BuildFriendEntry(requestRoleId, 0, playerInfo));
        }
        foreach (var blockedRoleId in dbFriend.Blacklist)
        {
            playerInfoMap.TryGetValue(blockedRoleId, out var playerInfo);
            response.Blacklist.Add(_friendProtoManager.BuildFriendEntry(blockedRoleId, 0, playerInfo));
        }

        // 4. 拉取推荐好友列表（排除自己、已有好友、收到/发出的待处理申请与黑名单，优先推荐在线玩家）
        var excludedRoleIds = new HashSet<long> { myRoleId };
        foreach (var (friendRoleId, _) in friendRoleIds)
        {
            excludedRoleIds.Add(friendRoleId);
        }
        foreach (var requestRoleId in dbFriend.Requests)
        {
            excludedRoleIds.Add(requestRoleId);
        }
        foreach (var sentRequestRoleId in dbFriend.SentRequests)
        {
            excludedRoleIds.Add(sentRequestRoleId);
        }
        foreach (var blockedRoleId in dbFriend.Blacklist)
        {
            excludedRoleIds.Add(blockedRoleId);
        }

        var recommendPlayers = await _playerMgrService.GetRecommendPlayersAsync(excludedRoleIds, 10);
        foreach (var recommendPlayer in recommendPlayers)
        {
            response.Recommends.Add(_friendProtoManager.BuildFriendEntry(recommendPlayer.RoleId, 0, recommendPlayer));
        }

        return new CenterFriendListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）高并发处理单边好友操作（6=移出黑名单、7=送礼加好感），仅操作自身 DbFriend 无需阻塞在 FriendMgrActor。
     */
    public async Task<CenterFriendActionAnswer> HandleSingleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        var targetRoleId = friendActionReq.TargetRoleId;
        if (targetRoleId <= 0L || targetRoleId == friendActor.Id.RoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var friendState = await EnsureFriendStateAsync(friendActor);
        var myFriendDoc = friendState.FriendDoc;
        var targetRoleKey = targetRoleId.ToString();
        var intimacy = 0;

        switch (friendActionReq.ActionType)
        {
            case 6:
                if (myFriendDoc.Blacklist.Remove(targetRoleId))
                {
                    await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                }
                break;

            case 7:
                if (!myFriendDoc.Friends.TryGetValue(targetRoleKey, out var currentIntimacy))
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "对方不是您的好友" };
                }
                intimacy = currentIntimacy + 10;
                myFriendDoc.Friends[targetRoleKey] = intimacy;
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            default:
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "未知好友操作" };
        }

        return new CenterFriendActionAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new FriendActionResp
            {
                Code = ErrorCode.ErrOk,
                TargetRoleId = targetRoleId,
                Intimacy = intimacy
            }
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）响应 FriendMgrActor 快照查询，返回当前角色好友数与相对目标的关系状态。
     */
    public async Task<FriendSnapshotAnswer> HandleFriendSnapshotAsync(FriendActor friendActor, FriendSnapshotAsk snapshotAsk)
    {
        var friendState = await EnsureFriendStateAsync(friendActor);
        var dbFriend = friendState.FriendDoc;
        var peerRoleId = snapshotAsk.PeerRoleId;
        return new FriendSnapshotAnswer
        {
            FriendCount = dbFriend.Friends.Count,
            IsFriend = dbFriend.Friends.ContainsKey(peerRoleId.ToString()),
            IsBlacklisted = dbFriend.Blacklist.Contains(peerRoleId),
            HasRequest = dbFriend.Requests.Contains(peerRoleId)
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）响应 FriendMgrActor 已校验通过的双边变更指令，先改独占内存再落库。
     */
    public async Task<FriendApplyBilateralAnswer> HandleApplyBilateralAsync(FriendActor friendActor, FriendApplyBilateralAsk applyAsk)
    {
        var friendState = await EnsureFriendStateAsync(friendActor);
        var dbFriend = friendState.FriendDoc;
        var peerRoleId = applyAsk.PeerRoleId;
        var peerRoleKey = peerRoleId.ToString();
        var changed = false;

        switch (applyAsk.ActionType)
        {
            case 1:
                changed = applyAsk.IsInitiator
                    ? dbFriend.SentRequests.Add(peerRoleId)
                    : dbFriend.Requests.Add(peerRoleId);
                break;

            case 2:
                var removedRequest = dbFriend.Requests.Remove(peerRoleId);
                var removedSent = dbFriend.SentRequests.Remove(peerRoleId);
                var addedFriend = dbFriend.Friends.TryAdd(peerRoleKey, 0);
                changed = removedRequest || removedSent || addedFriend;
                break;

            case 3:
                changed = applyAsk.IsInitiator
                    ? dbFriend.Requests.Remove(peerRoleId)
                    : dbFriend.SentRequests.Remove(peerRoleId);
                break;

            case 4:
                changed = dbFriend.Friends.Remove(peerRoleKey);
                break;

            case 5:
                var removedFriend = dbFriend.Friends.Remove(peerRoleKey);
                var removedReq = dbFriend.Requests.Remove(peerRoleId);
                var removedSentReq = dbFriend.SentRequests.Remove(peerRoleId);
                var addedBlock = applyAsk.IsInitiator && dbFriend.Blacklist.Add(peerRoleId);
                changed = removedFriend || removedReq || removedSentReq || addedBlock;
                break;
        }

        if (changed)
        {
            await GameDb.Global.DbFriend.ReplaceAsync(dbFriend);
        }

        return new FriendApplyBilateralAnswer { Ok = true };
    }

    /*
     功能：（Center.FriendMgrActor 邮箱内）串行协调双边好友操作（1=申请、2=同意、3=拒绝、4=删友、5=拉黑）：并发读取双方 FriendActor 快照校验上限与约束，再并发提交双方 FriendActor 落库。
     */
    public async Task<CenterFriendActionAnswer> HandleBilateralFriendActionAsync(FriendMgrActor friendMgrActor, CenterFriendActionAsk friendActionAsk)
    {
        _ = friendMgrActor;
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        var myRoleId = friendActionAsk.RoleId;
        var targetRoleId = friendActionReq.TargetRoleId;
        var actionType = friendActionReq.ActionType;

        if (actionType is < 1 or > 5)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "未知好友操作" };
        }
        if (targetRoleId <= 0L || targetRoleId == myRoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetPlayerInfo = await _playerMgrService.GetPlayerInfoAsync(targetRoleId);
        if (targetPlayerInfo is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在" };
        }

        // 1. 并发拉取双方 FriendActor 快照（因当前在 FriendMgrActor 单邮箱内串行执行，期间不会有其他双边操作插入）
        var mySnapshotTask = _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendSnapshotAsk, FriendSnapshotAnswer>(
            new FriendActorId(myRoleId),
            new FriendSnapshotAsk { PeerRoleId = targetRoleId });
        var targetSnapshotTask = _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendSnapshotAsk, FriendSnapshotAnswer>(
            new FriendActorId(targetRoleId),
            new FriendSnapshotAsk { PeerRoleId = myRoleId });
        await Task.WhenAll(mySnapshotTask, targetSnapshotTask);

        var mySnapshot = mySnapshotTask.Result;
        var targetSnapshot = targetSnapshotTask.Result;
        if (mySnapshot is null || targetSnapshot is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "好友服务繁忙" };
        }

        // 2. 在单邮箱内串行校验双边业务约束与双方好友数量上限
        if (actionType == 1)
        {
            if (mySnapshot.IsFriend)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
            }
            if (mySnapshot.IsBlacklisted || targetSnapshot.IsBlacklisted)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "双方存在拉黑关系，无法发送好友申请" };
            }
            if (mySnapshot.FriendCount >= MaxFriends)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendLimitReached, Message = "您的好友数量已达上限" };
            }
            if (targetSnapshot.FriendCount >= MaxFriends)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendLimitReached, Message = "对方好友数量已达上限" };
            }
        }
        else if (actionType == 2)
        {
            if (!mySnapshot.HasRequest)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "该好友申请不存在或已被处理" };
            }
            if (mySnapshot.IsFriend)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
            }
            if (mySnapshot.FriendCount >= MaxFriends)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendLimitReached, Message = "您的好友数量已达上限" };
            }
            if (targetSnapshot.FriendCount >= MaxFriends)
            {
                return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendLimitReached, Message = "对方好友数量已达上限" };
            }
        }

        // 3. 并发驱动双方 FriendActor 落库提交双边关系变更
        var applyMyTask = _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendApplyBilateralAsk, FriendApplyBilateralAnswer>(
            new FriendActorId(myRoleId),
            new FriendApplyBilateralAsk { ActionType = actionType, PeerRoleId = targetRoleId, IsInitiator = true });
        var applyTargetTask = _actorManager.CallProtoAsync<FriendActorId, FriendActorState, FriendApplyBilateralAsk, FriendApplyBilateralAnswer>(
            new FriendActorId(targetRoleId),
            new FriendApplyBilateralAsk { ActionType = actionType, PeerRoleId = myRoleId, IsInitiator = false });
        await Task.WhenAll(applyMyTask, applyTargetTask);

        return new CenterFriendActionAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new FriendActionResp
            {
                Code = ErrorCode.ErrOk,
                TargetRoleId = targetRoleId,
                Intimacy = 0
            }
        };
    }
}
