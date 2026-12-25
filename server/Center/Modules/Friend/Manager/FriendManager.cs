using Center.Modules.Friend.Actor;
using Center.Modules.Player;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Mongo;
using Proto;
using Rpc;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 好友与黑名单核心管理器，运行于 FriendActor 邮箱上下文。
 按角色首次访问懒加载 DbFriend 至内存缓存，后续查询零查库；关系变更先改内存再落库。
 */
public sealed class FriendManager
{
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private FriendProtoManager _friendProtoManager = null!;

    /*
     功能：（Center.FriendActor 邮箱内）优先读取内存缓存，未命中时从 MongoDB 懒加载或初始化空好友文档并落库。
     */
    private static async Task<DbFriend> GetOrLoadFriendDocAsync(FriendActorState friendState, long roleId)
    {
        if (friendState.FriendDocs.TryGetValue(roleId, out var cachedDoc))
        {
            return cachedDoc;
        }

        var persistedDoc = await GameDb.Global.DbFriend.FindByIdAsync(roleId);
        if (persistedDoc is not null)
        {
            friendState.FriendDocs[roleId] = persistedDoc;
            return persistedDoc;
        }

        var createdDoc = new DbFriend { RoleId = roleId };
        friendState.FriendDocs[roleId] = createdDoc;
        await GameDb.Global.DbFriend.InsertAsync(createdDoc);
        return createdDoc;
    }

    /*
     功能：（Center.FriendActor 邮箱内）优先从在线快照与内存档案缓存获取目标角色信息，仅离线未命中时查询一次 MongoDB。
     */
    private async Task<FriendRelationDoc?> ResolveTargetRoleProfileAsync(FriendActorState friendState, long targetRoleId)
    {
        var onlineSnapshot = _playerMgrService.TryGetOnlineSnapshot(targetRoleId);
        if (onlineSnapshot is not null)
        {
            var onlineRelation = _friendProtoManager.BuildRelationFromOnlinePlayer(onlineSnapshot);
            friendState.RoleProfiles[targetRoleId] = onlineRelation;
            return onlineRelation;
        }

        if (friendState.RoleProfiles.TryGetValue(targetRoleId, out var cachedProfile))
        {
            return cachedProfile;
        }

        var targetRole = await GameDb.Global.DbRole.FindByIdAsync(targetRoleId);
        if (targetRole is null || targetRole.Deleted)
        {
            return null;
        }

        var roleRelation = _friendProtoManager.BuildRelationFromRole(targetRole);
        friendState.RoleProfiles[targetRoleId] = roleRelation;
        return roleRelation;
    }

    /*
     功能：（Center.FriendActor 邮箱内）从内存态读取好友、申请与黑名单列表并结合实时在线快照组装返回。
     */
    public async Task<CenterFriendListAnswer> HandleFriendListAsync(FriendActor friendActor, CenterFriendListAsk friendListAsk)
    {
        // 1. 获取 FriendActor 状态并按需懒加载当前角色好友文档
        var friendState = friendActor.StateOrInsert(() => new FriendActorState());
        var dbFriend = await GetOrLoadFriendDocAsync(friendState, friendListAsk.RoleId);
        var response = new FriendListResp { Code = ErrorCode.ErrOk };

        // 2. 分别转换好友、申请与黑名单列表并补齐实时在线状态
        foreach (var relationDoc in dbFriend.Friends)
        {
            response.Friends.Add(_friendProtoManager.BuildFriendEntry(relationDoc, _playerMgrService.TryGetOnlineSnapshot(relationDoc.RoleId)));
        }
        foreach (var relationDoc in dbFriend.Requests)
        {
            response.Requests.Add(_friendProtoManager.BuildFriendEntry(relationDoc, _playerMgrService.TryGetOnlineSnapshot(relationDoc.RoleId)));
        }
        foreach (var relationDoc in dbFriend.Blacklist)
        {
            response.Blacklist.Add(_friendProtoManager.BuildFriendEntry(relationDoc, _playerMgrService.TryGetOnlineSnapshot(relationDoc.RoleId)));
        }

        return new CenterFriendListAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = response
        };
    }

    /*
     功能：（Center.FriendActor 邮箱内）先在内存态原子执行申请/同意/拒绝/删友/拉黑/解除拉黑/送礼，再同步落库。
     */
    public async Task<CenterFriendActionAnswer> HandleFriendActionAsync(FriendActor friendActor, CenterFriendActionAsk friendActionAsk)
    {
        // 1. 校验目标角色 ID 合法性并解析目标角色档案
        var friendState = friendActor.StateOrInsert(() => new FriendActorState());
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        if (friendActionReq.TargetRoleId <= 0L || friendActionReq.TargetRoleId == friendActionAsk.RoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetProfile = await ResolveTargetRoleProfileAsync(friendState, friendActionReq.TargetRoleId);
        if (targetProfile is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在" };
        }

        // 2. 刷新发起方角色档案缓存并获取双方内存好友文档
        var selfRelation = new FriendRelationDoc
        {
            RoleId = friendActionAsk.RoleId,
            SectorId = friendActionAsk.SectorId,
            Name = friendActionAsk.RoleName,
            Profession = friendActionAsk.Profession,
            Level = friendActionAsk.Level,
            CombatPower = friendActionAsk.CombatPower
        };
        friendState.RoleProfiles[friendActionAsk.RoleId] = selfRelation;

        var myFriendDoc = await GetOrLoadFriendDocAsync(friendState, friendActionAsk.RoleId);
        var targetFriendDoc = await GetOrLoadFriendDocAsync(friendState, friendActionReq.TargetRoleId);
        var intimacy = 0;

        // 3. 按操作类型先更新内存再落库：1=申请、2=同意、3=拒绝、4=删友、5=拉黑、6=解除拉黑、7=送礼增亲密度
        switch (friendActionReq.ActionType)
        {
            case 1:
                if (myFriendDoc.Friends.Any(item => item.RoleId == friendActionReq.TargetRoleId))
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendAlreadyExists, Message = "对方已是您的好友" };
                }
                if (!targetFriendDoc.Requests.Any(item => item.RoleId == friendActionAsk.RoleId))
                {
                    targetFriendDoc.Requests.Add(_friendProtoManager.CloneRelation(selfRelation));
                    await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                }
                break;

            case 2:
                myFriendDoc.Requests.RemoveAll(item => item.RoleId == friendActionReq.TargetRoleId);
                if (!myFriendDoc.Friends.Any(item => item.RoleId == friendActionReq.TargetRoleId))
                {
                    myFriendDoc.Friends.Add(_friendProtoManager.CloneRelation(targetProfile));
                }
                if (!targetFriendDoc.Friends.Any(item => item.RoleId == friendActionAsk.RoleId))
                {
                    targetFriendDoc.Friends.Add(_friendProtoManager.CloneRelation(selfRelation));
                }
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;

            case 3:
                myFriendDoc.Requests.RemoveAll(item => item.RoleId == friendActionReq.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 4:
                myFriendDoc.Friends.RemoveAll(item => item.RoleId == friendActionReq.TargetRoleId);
                targetFriendDoc.Friends.RemoveAll(item => item.RoleId == friendActionAsk.RoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                await GameDb.Global.DbFriend.ReplaceAsync(targetFriendDoc);
                break;

            case 5:
                myFriendDoc.Friends.RemoveAll(item => item.RoleId == friendActionReq.TargetRoleId);
                if (!myFriendDoc.Blacklist.Any(item => item.RoleId == friendActionReq.TargetRoleId))
                {
                    myFriendDoc.Blacklist.Add(_friendProtoManager.CloneRelation(targetProfile));
                }
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 6:
                myFriendDoc.Blacklist.RemoveAll(item => item.RoleId == friendActionReq.TargetRoleId);
                await GameDb.Global.DbFriend.ReplaceAsync(myFriendDoc);
                break;

            case 7:
                var friendEntry = myFriendDoc.Friends.FirstOrDefault(item => item.RoleId == friendActionReq.TargetRoleId);
                if (friendEntry is null)
                {
                    return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "对方不是您的好友" };
                }
                friendEntry.Intimacy += 10;
                intimacy = friendEntry.Intimacy;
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
