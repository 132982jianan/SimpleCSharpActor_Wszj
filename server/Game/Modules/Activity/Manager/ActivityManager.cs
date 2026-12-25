using Common.Di;
using Common.Time;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Activity.Manager;

/*
 功能：签到、七日目标、每日活跃度宝箱与战令等级运营活动管理器，在 PlayerActor 邮箱内串行校验资格并发放活动奖励。
 */
public sealed class ActivityManager
{
    [Inject] private PlayerService _playerService = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）校验并领取每日签到、七日目标、活跃度宝箱与战令等级奖励，随后刷新货币与红点。
     */
    public async Task HandleActivityClaimAsync(PlayerActor playerActor, ActivityClaimReq activityClaimReq)
    {
        // 1. 初始化活动领奖响应并读取当日日期键
        var playerState = playerActor.MustState();
        var dbRole = playerState.DbRole;
        var todayKey = GameClock.Global.CurrentDayKey();
        var response = new ActivityClaimResp
        {
            Code = ErrorCode.ErrOk,
            ActivityType = activityClaimReq.ActivityType,
            TargetId = activityClaimReq.TargetId
        };

        // 2. 按活动类型校验领取资格、写入防重领标记并发放绑定钻石与养成材料
        switch (activityClaimReq.ActivityType)
        {
            case 1:
                // 每日签到
                if (string.Equals(dbRole.LastSignInDay, todayKey, StringComparison.Ordinal))
                {
                    _playerService.PushToPlayer(playerState, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                dbRole.LastSignInDay = todayKey;
                dbRole.SignInDays++;
                _playerService.AddCurrency(dbRole, CurrencyType.CurrencyBindDiamond, 100L);
                await _playerService.AddItemToBagAsync(playerState, 2001, 2, bound: true);
                response.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyBindDiamond, Value = 100L });
                response.Rewards.Add(new IntPair { Key = 2001, Value = 2 });
                break;

            case 2:
            case 3:
            case 4:
                if (activityClaimReq.ActivityType == 3 && dbRole.DailyActivity < activityClaimReq.TargetId)
                {
                    _playerService.PushToPlayer(playerState, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                if (activityClaimReq.ActivityType == 4 && dbRole.BattlePassLevel < activityClaimReq.TargetId)
                {
                    _playerService.PushToPlayer(playerState, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                var claimKey = $"{activityClaimReq.ActivityType}:{activityClaimReq.TargetId}";
                if (dbRole.ClaimedActivities.Contains(claimKey))
                {
                    _playerService.PushToPlayer(playerState, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                dbRole.ClaimedActivities.Add(claimKey);
                _playerService.AddCurrency(dbRole, CurrencyType.CurrencyBindDiamond, 200L);
                await _playerService.AddItemToBagAsync(playerState, 2002, 2, bound: true);
                response.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyBindDiamond, Value = 200L });
                response.Rewards.Add(new IntPair { Key = 2002, Value = 2 });
                break;

            default:
                _playerService.PushToPlayer(playerState, new ActivityClaimResp { Code = ErrorCode.ErrInvalidParam });
                return;
        }

        // 3. 标记脏数据，同步货币与红点并下发领奖结果
        playerState.Dirty = true;
        _playerService.PushCurrencyUpdate(playerState);
        _playerService.PushRedPoints(playerState);
        _playerService.PushToPlayer(playerState, response);
    }
}
