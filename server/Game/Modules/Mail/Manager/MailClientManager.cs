using Common.Di;
using Common.Rpc;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Mail.Manager;

/*
 功能：Game 侧邮件管理器，零直连数据库，统一通过 Center.MailActor 完成列表查询、防重领附件与删除操作，
 领取成功后在 PlayerActor 邮箱内串行发放货币与背包道具。
 */
public sealed class MailClientManager
{
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）查询角色有效邮件列表并将结果下发客户端。
     */
    public async Task HandleMailListAsync(PlayerActor playerActor, MailListReq mailListReq)
    {
        // 1. 向 Center.MailActor 发起邮件列表查询 RPC
        var playerState = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.MailListAsync(new CenterMailListAsk
            {
                RoleId = playerState.DbRole.RoleId,
                Req = mailListReq
            }, callOptions));

        // 2. 推送查询结果或服务繁忙错误码
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new MailListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）请求 Center.MailActor 原子标记邮件已领并取回附件明细，随后在本地发放货币与背包道具。
     */
    public async Task HandleMailClaimAsync(PlayerActor playerActor, MailClaimReq mailClaimReq)
    {
        // 1. 向 Center.MailActor 发起单封或一键领取请求（由 MailActor 内存态严格串行防重领）
        var playerState = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.MailClaimAsync(new CenterMailClaimAsk
            {
                RoleId = playerState.DbRole.RoleId,
                Req = mailClaimReq
            }, callOptions));

        if (answer is not { Ok: true, Resp: not null })
        {
            _playerService.PushToPlayer(playerState, new MailClaimResp
            {
                Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy)
            });
            return;
        }

        // 2. 在 PlayerActor 邮箱内按 Center 返回的附件明细发放货币与背包道具
        var response = answer.Resp;
        if (response.Code == ErrorCode.ErrOk && response.Rewards.Count > 0)
        {
            foreach (var rewardPair in response.Rewards)
            {
                if (rewardPair.Key < 0)
                {
                    var currencyType = (CurrencyType)(-rewardPair.Key);
                    _playerService.AddCurrency(playerState.DbRole, currencyType, rewardPair.Value);
                }
                else
                {
                    await _playerService.AddItemToBagAsync(playerState, rewardPair.Key, (int)Math.Max(1L, rewardPair.Value), bound: false);
                }
            }

            playerState.Dirty = true;
            _playerService.PushCurrencyUpdate(playerState);
        }

        // 3. 推送领取结果回执给客户端
        _playerService.PushToPlayer(playerState, response);
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.MailActor）请求 Center.MailActor 删除指定邮件或一键清理已领取邮件并下发回执。
     */
    public async Task HandleMailDeleteAsync(PlayerActor playerActor, MailDeleteReq mailDeleteReq)
    {
        // 1. 向 Center.MailActor 发起邮件删除 RPC
        var playerState = playerActor.MustState();
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.MailDeleteAsync(new CenterMailDeleteAsk
            {
                RoleId = playerState.DbRole.RoleId,
                Req = mailDeleteReq
            }, callOptions));

        // 2. 推送删除回执或降级错误码
        _playerService.PushToPlayer(playerState, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new MailDeleteResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }
}
