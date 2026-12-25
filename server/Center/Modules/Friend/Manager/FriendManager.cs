using Center.Modules.Friend.Actor;
using Center.Modules.Player;
using Common.Db;
using Common.Di;
using Common.Mongo;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 好友与黑名单核心管理器，运行于 FriendActor 邮箱上下文。
 DbFriend 仅保存纯 RoleId 与亲密度关系，好友展示摘要统一从 CenterPlayerMgrService 并发缓存获取。
 */
public sealed class FriendManager
{
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private FriendProtoManager _friendProtoManager = null!;

    /*
     功能：（Center.FriendActor 邮箱内）获取或初始化 FriendActor 状态：未初始化时从 MongoDB 全量加载 DbFriend 并写入 Actor State。
     */
    private static async Task<FriendActorState> EnsureFriendStateAsync(FriendActor friendActor)
    {
        if (friendActor.State is { } existingState)
        {
            return existingState;
        }

        var friendState = new FriendActorState();
        var allFriendDocs = await GameDb.Global.DbFriend.Raw.Find(Builders<DbFriend>.Filter.Empty).ToListAsync();
        foreach (var dbFriend in allFriendDocs)
        {
            friendState.FriendDocs[dbFriend.RoleId] = dbFriend;
        }

        friendActor.SetState(friendState);
        return friendState;
    }

    /*
     功能：（Center.FriendActor 邮箱内）从内存读取角色好友文档；新角色不存在时先写入内存再插入落库。
     */
    private static async Task<DbFriend> GetOrCreateFriendDocAsync(FriendActorState friendState, long roleId)
    {
        if (friendState.FriendDocs.TryGetValue(roleId, out var existingDoc))
        {
            return existingDoc;
        }

        var createdDoc = new DbFriend { RoleId = roleId };
        friendState.FriendDocs[roleId] = createdDoc;
        await GameDb.Global.DbFriend.InsertAsync(createdDoc);
        return createdDoc;
    }

    /*
     功能：（Center.FriendActor 邮箱内）从内存读取好友/申请/黑名单 RoleId，并发向各 RoleCacheActor 拉取摘要并结合在线状态组装返回。
     */
    public async Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        // 1. 获取或初始化 FriendActor 内存态，并读取当前角色好友关系文档
        var friendState = await EnsureFriendStateAsync(friendActor);
        var dbFriend = await GetOrCreateFriendDocAsync(friendState, friendListAsk.RoleId);

        // 2. 收集全部待展示的角色 ID 并并发向 RoleCacheActor 批量拉取摘要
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

        return new CenterFriendListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）校验目标角色存在性后，先在内存态原子执行申请/同意/拒绝/删友/拉黑/解除拉黑/送礼，再同步落库。
     */
    public async Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        // 1. 获取或初始化 FriendActor 内存态，校验目标角色 ID 合法性并通过 RoleCacheActor 确认目标角色存在
        var friendState = await EnsureFriendStateAsync(friendActor);
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        if (friendActionReq.TargetRoleId <= 0L || friendActionReq.TargetRoleId == friendActionAsk.RoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetPlayerInfo = await _playerMgrService.GetPlayerInfoAsync(friendActionReq.TargetRoleId);
        if (targetPlayerInfo is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在" };
        }

        // 2. 获取双方内存好友关系文档
        var myFriendDoc = await GetOrCreateFriendDocAsync(friendState, friendActionAsk.RoleId);
        var targetFriendDoc = await GetOrCreateFriendDocAsync(friendState, friendActionReq.TargetRoleId);
        var myRoleKey = friendActionAsk.RoleId.ToString();
        var targetRoleKey = friendActionReq.TargetRoleId.ToString();
        var intimacy = 0;

        // 3. 按操作类型先更新内存关系再落库：1=申请、2=同意、3=拒绝、4=删友、5=拉黑、6=解除拉黑、7=送礼增亲密度
        switch (friendActionReq.ActionType)
        {
            case 1:
                if (myFriendDoc.Friends.ContainsKey(targetRoleKey))
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
                }
                if (!targetFriendDoc.Requests.Contains(friendActionAsk.RoleId))
                {
                    targetFriendDoc.Requests.Add(friendActionAsk.RoleId);
                    await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                }
                break;

            case 2:
                myFriendDoc.Requests.RemoveAll(roleId => roleId == friendActionReq.TargetRoleId);
                myFriendDoc.Friends.TryAdd(targetRoleKey, 0);
                targetFriendDoc.Friends.TryAdd(myRoleKey, 0);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;

            case 3:
                myFriendDoc.Requests.RemoveAll(roleId => roleId == friendActionReq.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 4:
                myFriendDoc.Friends.Remove(targetRoleKey);
                targetFriendDoc.Friends.Remove(myRoleKey);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;

            case 5:
                myFriendDoc.Friends.Remove(targetRoleKey);
                if (!myFriendDoc.Blacklist.Contains(friendActionReq.TargetRoleId))
                {
                    myFriendDoc.Blacklist.Add(friendActionReq.TargetRoleId);
                }
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 6:
                myFriendDoc.Blacklist.RemoveAll(roleId => roleId == friendActionReq.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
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

        // 4. 返回操作成功与最新亲密度结果
        return new CenterFriendActionAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new FriendActionResp
            {
                Code = ErrorCode.ErrOk,
                TargetRoleId = friendActionReq.TargetRoleId,
                Intimacy = intimacy
            }
        };
    }
}
