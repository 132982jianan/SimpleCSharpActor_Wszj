using Center.Modules.Friend.Actor;
using Center.Modules.Cache.CenterPlayerInfo;
using Common.Db;
using Common.Di;
using Common.Mongo;
using Proto;
using Rpc;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 单角色好友与黑名单核心管理器，运行于按 RoleId 分片的 FriendActor 邮箱上下文。
 每个 FriendActor 仅独占加载并维护当前角色自己的 DbFriend，展示摘要统一从 CenterPlayerInfoService 并发缓存获取。
 */
public sealed class FriendManager
{
    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private FriendProtoManager _friendProtoManager = null!;

    /*
     功能：（Center.FriendActor 邮箱内）获取或初始化当前角色好友状态：未初始化时仅按 RoleId 加载自己的 DbFriend 并写入 Actor State。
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
     功能：（Center.FriendActor 邮箱内）从自身内存集合读取好友/申请/黑名单 RoleId，并从 CenterPlayerInfoService 并发获取展示摘要。
     */
    public async Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        // 1. 获取或初始化当前角色自己的 FriendActor 内存态
        var friendState = await EnsureFriendStateAsync(friendActor);
        var dbFriend = friendState.FriendDoc;

        // 2. 收集全部待展示的角色 ID 并批量从统一玩家缓存获取摘要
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

        // 3. 基于统一玩家摘要缓存（含实时在线状态）分别组装好友、申请与黑名单列表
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

        // 4. 拉取推荐好友列表（排除自己、已有好友、待处理申请与黑名单，优先推荐在线玩家）
        var excludedRoleIds = new HashSet<long> { friendActor.Id.RoleId };
        foreach (var (friendRoleId, _) in friendRoleIds)
        {
            excludedRoleIds.Add(friendRoleId);
        }
        foreach (var requestRoleId in dbFriend.Requests)
        {
            excludedRoleIds.Add(requestRoleId);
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
     功能：（Center.FriendActor 邮箱内）仅操作当前角色自己的好友/申请/黑名单集合并落库（双边目标方的同步由 FriendService 在邮箱外串行衔接，杜绝交叉互调死锁）。
     */
    public async Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        var friendState = await EnsureFriendStateAsync(friendActor);
        var myFriendDoc = friendState.FriendDoc;
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        var targetRoleId = friendActionReq.TargetRoleId;
        var targetRoleKey = targetRoleId.ToString();
        var intimacy = 0;

        // 按操作类型先改自身内存再落库：1=申请校验、2=同意、3=拒绝、4=删友、5=拉黑、6=解除拉黑、7=送礼增亲密度
        switch (friendActionReq.ActionType)
        {
            case 1:
                if (myFriendDoc.Friends.ContainsKey(targetRoleKey))
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
                }
                break;

            case 2:
                myFriendDoc.Requests.Remove(targetRoleId);
                myFriendDoc.Friends.TryAdd(targetRoleKey, 0);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 3:
                if (myFriendDoc.Requests.Remove(targetRoleId))
                {
                    await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                }
                break;

            case 4:
                if (myFriendDoc.Friends.Remove(targetRoleKey))
                {
                    await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                }
                break;

            case 5:
                myFriendDoc.Friends.Remove(targetRoleKey);
                myFriendDoc.Blacklist.Add(targetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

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
     功能：（Center.FriendService -> 目标 Center.FriendActor）受理来自对方的双边关系同步（1=收到申请、2=对方同意加友、4=对方解除好友），先改内存再落库。
     */
    public async Task<FriendSyncAnswer> HandleFriendSyncAsync(FriendActor friendActor, FriendSyncAsk friendSyncAsk)
    {
        var friendState = await EnsureFriendStateAsync(friendActor);
        var targetFriendDoc = friendState.FriendDoc;
        var fromRoleId = friendSyncAsk.FromRoleId;
        var fromRoleKey = fromRoleId.ToString();
        var changed = false;

        switch (friendSyncAsk.ActionType)
        {
            case 1:
                if (!targetFriendDoc.Friends.ContainsKey(fromRoleKey) && !targetFriendDoc.Blacklist.Contains(fromRoleId))
                {
                    changed = targetFriendDoc.Requests.Add(fromRoleId);
                }
                break;

            case 2:
                targetFriendDoc.Requests.Remove(fromRoleId);
                changed = targetFriendDoc.Friends.TryAdd(fromRoleKey, 0);
                break;

            case 4:
                changed = targetFriendDoc.Friends.Remove(fromRoleKey);
                break;
        }

        if (changed)
        {
            await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
        }

        return new FriendSyncAnswer { Ok = true };
    }
}
