using Common.Db;
using Common.Di;
using Common.Modules.Mail;
using Common.Mongo;
using Common.Time;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using MongoDB.Driver;
using Proto;

namespace Game.Modules.MailActivity.Manager;

/*
 功能：邮件收发领取删除与签到/七日/活跃度/战令运营活动管理器，在 PlayerActor 邮箱内串行处理邮件附件发放与活动领奖防重入。
 */
public sealed class MailActivityManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MailProtoManager _mailProtoManager = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）查询角色未过期的最近 50 封邮件并组装协议下发客户端。
     */
    public async Task HandleMailListAsync(PlayerActor playerActor, MailListReq listReq)
    {
        // 1. 按接收者 RoleId 与过期时间查询 MongoDB 中最近 50 封有效邮件
        var state = playerActor.MustState();
        var nowMillis = GameClock.Global.NowMillis;
        var mails = await GameDb.Global.DbMail.Raw
            .Find(mail => mail.ReceiverRoleId == state.DbRole.RoleId && mail.ExpireAt > nowMillis)
            .SortByDescending(mail => mail.SendTime)
            .Limit(50)
            .ToListAsync();

        // 2. 通过 MailProtoManager 转换邮件条目并推送列表响应
        var response = new MailListResp { Code = ErrorCode.ErrOk };
        foreach (var dbMail in mails)
        {
            response.Mails.Add(_mailProtoManager.BuildMailEntry(dbMail));
        }
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）查询单封或全部未领邮件，通过 MongoDB 原子标记防并发重领后发放货币与背包道具附件。
     */
    public async Task HandleMailClaimAsync(PlayerActor playerActor, MailClaimReq claimReq)
    {
        // 1. 构造单封或一键领取筛选条件并查询未领取邮件集合
        var state = playerActor.MustState();
        var roleId = state.DbRole.RoleId;
        var filter = claimReq.MailId > 0L
            ? Builders<DbMail>.Filter.Where(mail => mail.MailId == claimReq.MailId && mail.ReceiverRoleId == roleId && !mail.Claimed)
            : Builders<DbMail>.Filter.Where(mail => mail.ReceiverRoleId == roleId && !mail.Claimed);

        var unclaimedMails = await GameDb.Global.DbMail.Raw.Find(filter).ToListAsync();
        if (unclaimedMails.Count == 0)
        {
            _playerService.PushToPlayer(state, new MailClaimResp { Code = claimReq.MailId > 0L ? ErrorCode.MailAlreadyClaimed : ErrorCode.ErrOk });
            return;
        }

        // 2. 逐封执行 MongoDB 原子标记已领，成功后向角色发放货币与道具附件
        var response = new MailClaimResp { Code = ErrorCode.ErrOk };
        foreach (var mail in unclaimedMails)
        {
            // MongoDB 原子标记防并发重领
            var claimFilter = Builders<DbMail>.Filter.Where(item => item.MailId == mail.MailId && !item.Claimed);
            var claimUpdate = Builders<DbMail>.Update.Set(item => item.Claimed, true).Set(item => item.Read, true);
            var updateResult = await GameDb.Global.DbMail.Raw.UpdateOneAsync(claimFilter, claimUpdate);
            if (updateResult.ModifiedCount <= 0)
            {
                continue;
            }

            response.ClaimedIds.Add(mail.MailId);
            foreach (var attachment in mail.Attachments)
            {
                if (attachment.ItemId < 0)
                {
                    var currencyType = (CurrencyType)(-attachment.ItemId);
                    _playerService.AddCurrency(state.DbRole, currencyType, attachment.Count);
                }
                else
                {
                    await _playerService.AddItemToBagAsync(state, attachment.ItemId, (int)Math.Max(1L, attachment.Count), bound: false);
                }
                response.Rewards.Add(_mailProtoManager.BuildAttachmentProto(attachment));
            }
        }

        // 3. 标记脏数据、同步货币并推送邮件领取结果
        state.Dirty = true;
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> MongoDB）删除指定邮件或一键删除全部已领取邮件，并将已删除邮件 ID 列表下发客户端。
     */
    public async Task HandleMailDeleteAsync(PlayerActor playerActor, MailDeleteReq deleteReq)
    {
        // 1. 按单封指定或一键清理已领条件检索待删邮件 ID
        var state = playerActor.MustState();
        var roleId = state.DbRole.RoleId;
        var filter = deleteReq.MailId > 0L
            ? Builders<DbMail>.Filter.Where(mail => mail.MailId == deleteReq.MailId && mail.ReceiverRoleId == roleId)
            : Builders<DbMail>.Filter.Where(mail => mail.ReceiverRoleId == roleId && mail.Claimed);

        var targetMails = await GameDb.Global.DbMail.Raw.Find(filter).Project(mail => mail.MailId).ToListAsync();

        // 2. 批量从 MongoDB 删除目标邮件并下发删除回执
        if (targetMails.Count > 0)
        {
            await GameDb.Global.DbMail.Raw.DeleteManyAsync(Builders<DbMail>.Filter.In(mail => mail.MailId, targetMails));
        }

        var response = new MailDeleteResp { Code = ErrorCode.ErrOk };
        response.DeletedIds.AddRange(targetMails);
        _playerService.PushToPlayer(state, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验并领取每日签到、七日目标、活跃度宝箱与战令等级奖励，随后刷新货币与红点。
     */
    public async Task HandleActivityClaimAsync(PlayerActor playerActor, ActivityClaimReq claimReq)
    {
        // 1. 初始化活动领奖响应并读取当日日期键
        var state = playerActor.MustState();
        var role = state.DbRole;
        var todayKey = GameClock.Global.CurrentDayKey();
        var response = new ActivityClaimResp
        {
            Code = ErrorCode.ErrOk,
            ActivityType = claimReq.ActivityType,
            TargetId = claimReq.TargetId
        };

        // 2. 按活动类型校验领取资格、写入防重领标记并发放绑定钻石与养成材料
        switch (claimReq.ActivityType)
        {
            case 1:
                // 每日签到
                if (string.Equals(role.LastSignInDay, todayKey, StringComparison.Ordinal))
                {
                    _playerService.PushToPlayer(state, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                role.LastSignInDay = todayKey;
                role.SignInDays++;
                _playerService.AddCurrency(role, CurrencyType.CurrencyBindDiamond, 100L);
                await _playerService.AddItemToBagAsync(state, 2001, 2, bound: true);
                response.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyBindDiamond, Value = 100L });
                response.Rewards.Add(new IntPair { Key = 2001, Value = 2 });
                break;

            case 2:
            case 3:
            case 4:
                if (claimReq.ActivityType == 3 && role.DailyActivity < claimReq.TargetId)
                {
                    _playerService.PushToPlayer(state, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                if (claimReq.ActivityType == 4 && role.BattlePassLevel < claimReq.TargetId)
                {
                    _playerService.PushToPlayer(state, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                var claimKey = $"{claimReq.ActivityType}:{claimReq.TargetId}";
                if (role.ClaimedActivities.Contains(claimKey))
                {
                    _playerService.PushToPlayer(state, new ActivityClaimResp { Code = ErrorCode.ActivityAlreadyClaimed });
                    return;
                }
                role.ClaimedActivities.Add(claimKey);
                _playerService.AddCurrency(role, CurrencyType.CurrencyBindDiamond, 200L);
                await _playerService.AddItemToBagAsync(state, 2002, 2, bound: true);
                response.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyBindDiamond, Value = 200L });
                response.Rewards.Add(new IntPair { Key = 2002, Value = 2 });
                break;

            default:
                _playerService.PushToPlayer(state, new ActivityClaimResp { Code = ErrorCode.ErrInvalidParam });
                return;
        }

        // 3. 标记脏数据，同步货币与红点并下发领奖结果
        state.Dirty = true;
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushRedPoints(state);
        _playerService.PushToPlayer(state, response);
    }
}
