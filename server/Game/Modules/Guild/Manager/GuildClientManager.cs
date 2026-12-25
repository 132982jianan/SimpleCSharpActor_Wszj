using Common.Di;
using Common.Modules.Config;
using Common.Modules.Event;
using Common.Rpc;
using Common.Time;
using Game.Modules.Event;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Guild.Manager;

/*
 功能：Game 侧公会业务管理器，本服与跨服 100% 统一调用 Center.GuildMgrActor 独立命令，并在本地 PlayerActor 邮箱内负责货币预扣/回滚与公会归属同步。
 */
public sealed class GuildClientManager
{
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private EventService _eventService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）向 Center 公会管理器查询公会列表与本公会详情并下发客户端。
     */
    public async Task HandleGuildListAsync(PlayerActor playerActor, GuildListReq req)
    {
        // 1. 向 Center.GuildMgrActor 发起公会列表查询 RPC
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildListAsync(new CenterGuildListAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                Req = req
            }, callOptions));

        // 2. 下发查询结果或错误码给客户端
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new GuildListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）预扣金币并调用 Center 创建公会，成功时回写本地公会信息并发布入会事件，失败时原路退还。
     */
    public async Task HandleGuildCreateAsync(PlayerActor playerActor, GuildCreateReq req)
    {
        // 1. 读取建会金币消耗并执行本地预扣，不足时直接拒绝
        var state = playerActor.MustState();
        var role = state.DbRole;
        var createCost = _globalConfigModule.Current.GuildCreateGold;
        if (!_playerService.TrySpendCurrency(role, CurrencyType.CurrencyGold, createCost))
        {
            _playerService.PushToPlayer(state, new GuildCreateResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 2. 携带角色基础快照调用 Center.GuildMgrActor 创建公会
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildCreateAsync(new CenterGuildCreateAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Profession = role.Profession,
                Level = role.Level,
                CombatPower = role.CombatPower,
                Req = req
            }, callOptions));

        // 3. 成功时回写角色公会归属、同步货币并发布入会事件；失败时原路退还建会金币
        if (answer is { Ok: true, Resp: not null })
        {
            role.GuildId = answer.GuildId;
            role.GuildName = answer.GuildName;
            state.Dirty = true;
            _playerService.PushCurrencyUpdate(state);
            await _eventService.PublishAsync(new PlayerGuildJoinedEvent(playerActor, role.GuildId));
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.AddCurrency(role, CurrencyType.CurrencyGold, createCost);
            _playerService.PushToPlayer(state, new GuildCreateResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）携带角色快照调用 Center 申请或加入公会，成功时回写本地公会归属并发布入会事件。
     */
    public async Task HandleGuildJoinAsync(PlayerActor playerActor, GuildJoinReq req)
    {
        // 1. 携带角色快照向 Center.GuildMgrActor 发起入会请求
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildJoinAsync(new CenterGuildJoinAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Profession = role.Profession,
                Level = role.Level,
                CombatPower = role.CombatPower,
                Req = req
            }, callOptions));

        // 2. 成功时回写本地公会归属、发布入会事件并下发回包；失败时返回错误码
        if (answer is { Ok: true, Resp: not null })
        {
            role.GuildId = answer.GuildId;
            role.GuildName = answer.GuildName;
            state.Dirty = true;
            await _eventService.PublishAsync(new PlayerGuildJoinedEvent(playerActor, role.GuildId));
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.PushToPlayer(state, new GuildJoinResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）调用 Center 退出当前公会，成功时清空本地公会归属并推送退会结果。
     */
    public async Task HandleGuildLeaveAsync(PlayerActor playerActor, GuildLeaveReq req)
    {
        // 1. 向 Center.GuildMgrActor 发起退出公会请求
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildLeaveAsync(new CenterGuildLeaveAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                Req = req
            }, callOptions));

        // 2. 成功时清空角色本地公会字段并标记脏数据，随后推送响应
        if (answer is { Ok: true })
        {
            role.GuildId = 0L;
            role.GuildName = string.Empty;
            state.Dirty = true;
            _playerService.PushToPlayer(state, answer.Resp ?? new GuildLeaveResp { Code = ErrorCode.ErrOk });
        }
        else
        {
            _playerService.PushToPlayer(state, new GuildLeaveResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）转发公会管理操作至 Center 并下发处理回执。
     */
    public async Task HandleGuildManageAsync(PlayerActor playerActor, GuildManageReq req)
    {
        // 1. 调用 Center.GuildMgrActor 执行公会管理命令
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildManageAsync(new CenterGuildManageAsk
            {
                RoleId = state.DbRole.RoleId,
                SectorId = state.DbRole.SectorId,
                Req = req
            }, callOptions));

        // 2. 将管理结果或错误码推送给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new GuildManageResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）校验每日捐献上限并预扣货币后调用 Center 执行公会捐献，成功时结算公会贡献，失败时原路退还。
     */
    public async Task HandleGuildDonateAsync(PlayerActor playerActor, GuildDonateReq req)
    {
        // 1. 校验角色当日公会捐献次数是否达到上限（每日最多 3 次）
        var state = playerActor.MustState();
        var role = state.DbRole;
        var dayKey = GameClock.Global.CurrentDayKey();
        role.GuildDailyDonateCount.TryGetValue(dayKey, out var donatedCount);
        if (donatedCount >= 3)
        {
            _playerService.PushToPlayer(state, new GuildDonateResp { Code = ErrorCode.GuildDonateLimit });
            return;
        }

        // 2. 按捐献档位确定消耗货币并执行预扣
        var currencyType = req.DonateType == 2 ? CurrencyType.CurrencyBindDiamond : CurrencyType.CurrencyGold;
        var cost = req.DonateType == 2 ? 50L : 1000L;
        if (!_playerService.TrySpendCurrency(role, currencyType, cost))
        {
            _playerService.PushToPlayer(state, new GuildDonateResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 3. 调用 Center.GuildMgrActor 累计公会资金并计算贡献奖励
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildDonateAsync(new CenterGuildDonateAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                Req = req
            }, callOptions));

        // 4. 成功时累加当日捐献次数、发放公会贡献并同步货币；失败时原路退还预扣货币
        if (answer is { Ok: true, Resp: not null })
        {
            role.GuildDailyDonateCount[dayKey] = donatedCount + 1;
            _playerService.AddCurrency(role, CurrencyType.CurrencyGuildContrib, answer.ContribGained);
            state.Dirty = true;
            _playerService.PushCurrencyUpdate(state);
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.AddCurrency(role, currencyType, cost);
            _playerService.PushToPlayer(state, new GuildDonateResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.GuildMgrActor）调用 Center 公会管理器升级公会科技并将结果下发客户端。
     */
    public async Task HandleGuildTechUpgradeAsync(PlayerActor playerActor, GuildTechUpgradeReq req)
    {
        // 1. 向 Center.GuildMgrActor 发起公会科技升级请求
        var state = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.GuildTechUpgradeAsync(new CenterGuildTechUpgradeAsk
            {
                RoleId = state.DbRole.RoleId,
                SectorId = state.DbRole.SectorId,
                Req = req
            }, callOptions));

        // 2. 下发科技升级回执或错误码给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new GuildTechUpgradeResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }
}
