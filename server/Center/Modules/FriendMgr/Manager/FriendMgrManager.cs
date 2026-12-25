using Center.Modules.Cache.CenterPlayerInfo;
using Center.Modules.Friend;
using Center.Modules.FriendMgr.Actor;
using Common.Di;
using Proto;
using Rpc;

namespace Center.Modules.FriendMgr.Manager;

/*
 功能：Center 按区服分片的好友管理中枢管理器，运行于 FriendMgrActor(SectorId) 邮箱上下文。
 仅负责串行协调同区服双边关系与上限敏感操作（1=申请、2=同意、3=拒绝、4=删友、5=拉黑），通过 FriendService 单向驱动双方 FriendActor 落库。
 */
public sealed class FriendMgrManager
{
    private const int MaxFriends = 100;

    [Inject] private CenterPlayerInfoService _playerMgrService = null!;
    [Inject] private FriendService _friendService = null!;

    /*
     功能：（Center.FriendMgrActor 邮箱内）串行校验同区服归属、拉黑状态与双方好友上限，再并发通过 FriendService 提交双方 FriendActor 落库。
     */
    public async Task<CenterFriendActionAnswer> HandleBilateralFriendActionAsync(FriendMgrActor friendMgrActor, CenterFriendActionAsk friendActionAsk)
    {
        var friendActionReq = friendActionAsk.Req ?? new FriendActionReq();
        var myRoleId = friendActionAsk.RoleId;
        var targetRoleId = friendActionReq.TargetRoleId;
        var actionType = friendActionReq.ActionType;
        var sectorId = friendMgrActor.Id.SectorId;

        if (actionType is < 1 or > 5)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "未知好友操作" };
        }
        if (targetRoleId <= 0L || targetRoleId == myRoleId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家非法" };
        }

        var targetPlayerInfo = await _playerMgrService.GetPlayerInfoAsync(targetRoleId);
        if (targetPlayerInfo is null || targetPlayerInfo.SectorId != sectorId)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.FriendTargetNotFound, Message = "目标玩家不存在或不在当前区服" };
        }

        // 1. 并发拉取双方 FriendActor 快照（当前处于本区 FriendMgrActor 单邮箱串行保护中）
        var mySnapshotTask = _friendService.GetFriendSnapshotAsync(myRoleId, targetRoleId);
        var targetSnapshotTask = _friendService.GetFriendSnapshotAsync(targetRoleId, myRoleId);
        await Task.WhenAll(mySnapshotTask, targetSnapshotTask);

        var mySnapshot = mySnapshotTask.Result;
        var targetSnapshot = targetSnapshotTask.Result;
        if (mySnapshot is null || targetSnapshot is null)
        {
            return new CenterFriendActionAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "好友服务繁忙" };
        }

        // 2. 在本区 FriendMgrActor 邮箱内串行校验双边业务约束与双方好友数量上限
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
        var applyMyTask = _friendService.ApplyBilateralAsync(myRoleId, actionType, targetRoleId, isInitiator: true);
        var applyTargetTask = _friendService.ApplyBilateralAsync(targetRoleId, actionType, myRoleId, isInitiator: false);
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
