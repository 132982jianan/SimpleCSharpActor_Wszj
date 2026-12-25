using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Net
{
    /*
     功能：MMO 服务端业务错误码中文文案映射（100% 对齐 ProtoModels.ErrorCode）。
     */
    public static class ErrorText
    {
        public static string Get(ErrorCode code)
        {
            int maxLen = ConfigManager.Global != null ? ConfigManager.Global.ChatMaxContentLen : GameConst.FallbackChatMaxContentLen;
            switch (code)
            {
                case ErrorCode.ErrOk: return "成功";
                case ErrorCode.ErrServerBusy: return "服务繁忙，请稍后再试";
                case ErrorCode.ErrInvalidParam: return "请求参数非法";
                case ErrorCode.ErrNotLoggedIn: return "尚未登录";
                case ErrorCode.ErrConfigNotFound: return "配置数据不存在";
                case ErrorCode.ErrCrossNotSupported: return "当前跨服节点不支持该操作";
                case ErrorCode.ErrTransferInvalid: return "跨服传送令牌已失效，请重新登录";
                case ErrorCode.ErrTransferInProgress: return "角色正在跨服传送中，请稍候";
                case ErrorCode.LoginInvalidAccount: return "登录账号名不合法";
                case ErrorCode.LoginAlreadyLogin: return "账号已在其他设备登录，已触发顶号，请重新登录";
                case ErrorCode.RoleNameInvalid: return "角色昵称不合法";
                case ErrorCode.RoleNameDuplicate: return "角色昵称已被占用";
                case ErrorCode.RoleSlotFull: return "当前区服角色栏位已满";
                case ErrorCode.RoleNotFound: return "角色不存在";
                case ErrorCode.ProfessionInvalid: return "职业选择无效";
                case ErrorCode.MapNotInScene: return "当前未在有效场景中";
                case ErrorCode.MapPositionBlocked: return "目标位置存在碰撞阻挡";
                case ErrorCode.MapPortalInvalid: return "传送阵或目标地图非法";
                case ErrorCode.MapLevelTooLow: return "角色等级不足，无法进入目标地图";
                case ErrorCode.MapLineNotFound: return "目标分线不存在或已满员";
                case ErrorCode.MapDropNotFound: return "掉落物已被拾取或消失";
                case ErrorCode.MapDropProtected: return "掉落物处于他人归属保护期内";
                case ErrorCode.MapNotDead: return "角色当前存活，无需复活";
                case ErrorCode.CombatDead: return "阵亡状态下无法操作";
                case ErrorCode.CombatControlled: return "处于控制状态，无法行动";
                case ErrorCode.CombatSkillNotLearned: return "尚未学会该技能";
                case ErrorCode.CombatSkillInCooldown: return "技能冷却中";
                case ErrorCode.CombatSkillNoCharges: return "技能充能层数不足";
                case ErrorCode.CombatMpNotEnough: return "法力值不足";
                case ErrorCode.CombatStaminaNotEnough: return "翻滚耐力不足";
                case ErrorCode.CombatTargetInvalid: return "目标无效、阵亡或超出射程";
                case ErrorCode.CombatSafeZoneProtected: return "安全区内禁止攻击其他玩家";
                case ErrorCode.CombatChanneling: return "正在引导施法中";
                case ErrorCode.CombatTalentPointNotEnough: return "天赋点数不足";
                case ErrorCode.CurrencyNotEnough: return "货币余额不足";
                case ErrorCode.BagFull: return "背包空间不足";
                case ErrorCode.ItemNotFound: return "背包道具不存在或数量不足";
                case ErrorCode.ItemNotUsable: return "该道具不可直接使用";
                case ErrorCode.EquipSlotInvalid: return "装备部位或职业不匹配";
                case ErrorCode.GrowthMaxLevel: return "已达当前养成上限";
                case ErrorCode.GrowthNotUnlocked: return "对应养成外观尚未解锁";
                case ErrorCode.MountForbiddenInMap: return "当前地图或战斗中禁止骑乘";
                case ErrorCode.QuestNotFound: return "任务不存在或未接取";
                case ErrorCode.QuestNotCompleted: return "任务目标尚未达成";
                case ErrorCode.QuestAlreadyClaimed: return "任务奖励已领取";
                case ErrorCode.DungeonNotFound: return "副本配置不存在";
                case ErrorCode.DungeonLimitReached: return "今日挑战次数已用尽";
                case ErrorCode.MatchAlreadyInQueue: return "已在跨服匹配队列中";
                case ErrorCode.MatchNotInQueue: return "当前未在匹配队列中";
                case ErrorCode.TowerFloorInvalid: return "爬塔层数非法或尚未通关前置层";
                case ErrorCode.GuildAlreadyJoined: return "您已加入公会";
                case ErrorCode.GuildNotJoined: return "您尚未加入任何公会";
                case ErrorCode.GuildNameDuplicate: return "公会名称已被占用";
                case ErrorCode.GuildNotFound: return "目标公会不存在";
                case ErrorCode.GuildFull: return "公会人数已满";
                case ErrorCode.GuildNoPermission: return "公会权限不足";
                case ErrorCode.GuildDonateLimit: return "今日公会捐献次数已用尽";
                case ErrorCode.TeamAlreadyInTeam: return "您已在队伍中";
                case ErrorCode.TeamNotInTeam: return "您尚未加入队伍";
                case ErrorCode.TeamNotFound: return "目标队伍不存在";
                case ErrorCode.TeamFull: return "队伍人数已满";
                case ErrorCode.TeamNoPermission: return "仅队长可执行该操作";
                case ErrorCode.FriendTargetNotFound: return "目标玩家不存在";
                case ErrorCode.FriendAlreadyExists: return "已是好友或已拉黑";
                case ErrorCode.FriendLimitReached: return "好友数量已达上限";
                case ErrorCode.ChatCooldown: return "发言过于频繁，请稍候";
                case ErrorCode.ChatContentInvalid: return $"聊天内容为空或超过 {maxLen} 字上限";
                case ErrorCode.AuctionItemNotFound: return "拍品不存在或已成交";
                case ErrorCode.AuctionCannotBuyOwn: return "不能购买自己寄售的拍品";
                case ErrorCode.AuctionBidTooLow: return "出价必须高于当前最高价";
                case ErrorCode.AuctionItemBound: return "绑定道具无法上架拍卖";
                case ErrorCode.ShopItemNotFound: return "商城商品不存在";
                case ErrorCode.ShopLimitReached: return "今日限购次数已用完";
                case ErrorCode.MailNotFound: return "邮件不存在";
                case ErrorCode.MailAlreadyClaimed: return "邮件附件已领取";
                case ErrorCode.ActivityAlreadyClaimed: return "活动奖励已领取或未达成条件";
                default: return $"错误码 {(int)code}";
            }
        }
    }
}
