using Common.Di;
using Common.Modules.Config;
using Common.Rpc;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Auction.Manager;

/*
 功能：Game 侧拍卖行管理器，本服与跨服统一通过 Center.AuctionActor 独立命令完成列表查询、上架、竞拍/一口价与下架流程。
 */
public sealed class AuctionClientManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private Cluster _cluster = null!;

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）查询拍卖行上架列表并将结果下发客户端。
     */
    public async Task HandleAuctionListAsync(PlayerActor playerActor, AuctionListReq req)
    {
        // 1. 提取当前玩家状态并向 Center 拍卖行发起列表查询 RPC
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.AuctionListAsync(new CenterAuctionListAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                Req = req
            }, callOptions));

        // 2. 组装成功回包或降级错误码推送给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new AuctionListResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）校验背包非绑定道具并预扣数量，调用 Center 拍卖行上架，失败时原路回滚背包道具。
     */
    public async Task HandleAuctionSellAsync(PlayerActor playerActor, AuctionSellReq req)
    {
        // 1. 校验待上架道具是否存在、数量是否充足及是否处于绑定状态
        var state = playerActor.MustState();
        var role = state.DbRole;
        var itemDoc = role.BagItems.FirstOrDefault(item => item.Uid == req.ItemUid);
        var sellCount = Math.Max(1, req.Count);
        if (itemDoc is null || itemDoc.Count < sellCount)
        {
            _playerService.PushToPlayer(state, new AuctionSellResp { Code = ErrorCode.ItemNotFound });
            return;
        }
        if (itemDoc.Bound)
        {
            _playerService.PushToPlayer(state, new AuctionSellResp { Code = ErrorCode.AuctionItemBound });
            return;
        }

        // 2. 构建道具快照并预扣本地背包数量，防止跨节点调用期间重复消耗
        var sellSnapshot = _playerService.BuildItemProto(itemDoc);
        sellSnapshot.Count = sellCount;
        var itemCfg = _mmoConfigModule.Tables.TbItemConfig.GetOrDefault(itemDoc.ItemId);
        var originalCount = itemDoc.Count;
        if (itemDoc.Count <= sellCount)
        {
            role.BagItems.Remove(itemDoc);
        }
        else
        {
            itemDoc.Count -= sellCount;
        }

        // 3. 调用 Center.AuctionActor 创建拍卖单
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.AuctionSellAsync(new CenterAuctionSellAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Category = itemCfg?.Category ?? 1,
                StartPrice = Math.Max(1L, req.StartPrice),
                BuyoutPrice = Math.Max(0L, req.BuyoutPrice),
                DurationHours = req.DurationHours,
                ItemSnapshot = sellSnapshot
            }, callOptions));

        // 4. 成功时标记脏数据并推送背包变更与上架回执；失败时全量回滚预扣道具
        if (answer is { Ok: true, Resp: not null })
        {
            state.Dirty = true;
            var bagPush = new BagUpdatePush();
            if (originalCount <= sellCount)
            {
                bagPush.RemovedUids.Add(itemDoc.Uid);
            }
            else
            {
                bagPush.ChangedItems.Add(_playerService.BuildItemProto(itemDoc));
            }
            _playerService.PushToPlayer(state, bagPush);
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            if (originalCount <= sellCount)
            {
                role.BagItems.Add(itemDoc);
            }
            else
            {
                itemDoc.Count = originalCount;
            }
            _playerService.PushToPlayer(state, new AuctionSellResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）估算并预扣钻石后调用 Center 竞拍或一口价购买，成功时按实际消耗退差价，失败时全额退还钻石。
     */
    public async Task HandleAuctionBidOrBuyAsync(PlayerActor playerActor, AuctionBidOrBuyReq req)
    {
        // 1. 确定预扣钻石金额，若一口价未传价格则先向 Center 拉取拍品一口价
        var state = playerActor.MustState();
        var role = state.DbRole;
        var costEstimate = req.BidPrice;
        if (req.Buyout && costEstimate <= 0L)
        {
            var listAnswer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
                centerRpcClient.AuctionListAsync(new CenterAuctionListAsk
                {
                    RoleId = role.RoleId,
                    SectorId = role.SectorId,
                    Req = new AuctionListReq()
                }, callOptions));
            if (listAnswer is { Ok: true, Resp: not null })
            {
                var found = listAnswer.Resp.Items.FirstOrDefault(item => item.AuctionId == req.AuctionId);
                if (found is not null)
                {
                    costEstimate = found.BuyoutPrice;
                }
            }
        }

        // 2. 校验并预扣钻石，余额不足直接返回错误码
        if (costEstimate <= 0L || !_playerService.TrySpendCurrency(role, CurrencyType.CurrencyDiamond, costEstimate))
        {
            _playerService.PushToPlayer(state, new AuctionBidOrBuyResp { Code = ErrorCode.CurrencyNotEnough });
            return;
        }

        // 3. 调用 Center.AuctionActor 执行竞拍或一口价结算
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.AuctionBidOrBuyAsync(new CenterAuctionBidOrBuyAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                RoleName = role.Name,
                Req = req
            }, callOptions));

        // 4. 成功时退还预扣差价并同步货币与回包；失败时全额退还预扣钻石
        if (answer is { Ok: true, Resp: not null })
        {
            var actualCost = answer.ActualCost;
            if (actualCost > 0L && actualCost < costEstimate)
            {
                _playerService.AddCurrency(role, CurrencyType.CurrencyDiamond, costEstimate - actualCost);
            }
            state.Dirty = true;
            _playerService.PushCurrencyUpdate(state);
            _playerService.PushToPlayer(state, answer.Resp);
        }
        else
        {
            _playerService.AddCurrency(role, CurrencyType.CurrencyDiamond, costEstimate);
            _playerService.PushToPlayer(state, new AuctionBidOrBuyResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
        }
    }

    /*
     功能：（Game.PlayerActor 邮箱内 -> Center.AuctionActor）请求 Center 取消本人指定拍卖单并将结果下发客户端。
     */
    public async Task HandleAuctionCancelAsync(PlayerActor playerActor, AuctionCancelReq req)
    {
        // 1. 向 Center.AuctionActor 发起撤单请求
        var state = playerActor.MustState();
        var role = state.DbRole;
        var answer = await _cluster.CallCenterAsync((centerRpcClient, callOptions) =>
            centerRpcClient.AuctionCancelAsync(new CenterAuctionCancelAsk
            {
                RoleId = role.RoleId,
                SectorId = role.SectorId,
                Req = req
            }, callOptions));

        // 2. 将撤单响应或错误码推送给玩家
        _playerService.PushToPlayer(state, answer is { Ok: true, Resp: not null }
            ? answer.Resp
            : new AuctionCancelResp { Code = (ErrorCode)(answer?.ErrorCode ?? (int)ErrorCode.ErrServerBusy) });
    }
}
