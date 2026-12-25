using Center.Modules.Auction.Actor;
using Center.Modules.Mail;
using Common.Db;
using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Id;
using Common.Mongo;
using Common.Time;
using MongoDB.Driver;
using Proto;
using Rpc;
using Serilog;

namespace Center.Modules.Auction.Manager;

/*
功能：Center 按区服隔离的拍卖行串行撮合与邮件清算管理器，运行于 AuctionActor 邮箱上下文。
*/
public sealed class AuctionManager
{
    [Inject] private IdService _idService = null!;
    [Inject] private GlobalConfigModule _globalConfigModule = null!;
    [Inject] private AuctionProtoManager _auctionProtoManager = null!;
    [Inject] private MailService _mailService = null!;

    /*
    功能：（Center.AuctionActor 邮箱内）首次访问时从 MongoDB 懒加载该区服全部在售拍品到 Actor 内存态。
    */
    private static async Task EnsureLoadedAsync(int sectorId, AuctionActorState state)
    {
        // 1. 已加载则直接返回，避免重复查库
        if (state.LoadedFromDb)
        {
            return;
        }

        // 2. 查询该区服全部在售拍品并写入内存索引
        var activeItems = await GameDb.Global.DbAuctionItem.Raw
            .Find(item => item.SectorId == sectorId && item.Status == DbAuctionItem.StatusActive)
            .ToListAsync();
        foreach (var auctionItem in activeItems)
        {
            state.ActiveItems[auctionItem.AuctionId] = auctionItem;
        }

        // 3. 标记该区服拍卖行内存态已初始化完成
        state.LoadedFromDb = true;
    }

    /*
    功能：（Center.AuctionActor 邮箱内）加载分区拍品并按过期时间、卖家、分类与关键字筛选返回在售列表。
    */
    public async Task<CenterAuctionListAnswer> HandleAuctionListAsync(AuctionActor actor, CenterAuctionListAsk listAsk)
    {
        // 1. 获取并懒加载当前区服 AuctionActor 内存态
        var state = actor.StateOrInsert(() => new AuctionActorState());
        await EnsureLoadedAsync(actor.Id.SectorId, state);

        // 2. 按上架时间倒序遍历在售拍品，过滤已过期及不符合筛选条件的条目
        var request = listAsk.Req ?? new AuctionListReq();
        var nowMillis = GameClock.Global.NowMillis;
        var response = new AuctionListResp { Code = ErrorCode.ErrOk };
        var keyword = (request.Keyword ?? string.Empty).Trim();

        foreach (var auctionItem in state.ActiveItems.Values.OrderByDescending(item => item.CreatedAt))
        {
            if (auctionItem.ExpireAt <= nowMillis)
            {
                continue;
            }
            if (request.OnlyMine && auctionItem.SellerRoleId != listAsk.RoleId)
            {
                continue;
            }
            if (request.Category > 0 && auctionItem.Category != request.Category)
            {
                continue;
            }
            if (!string.IsNullOrEmpty(keyword)
                && !auctionItem.SellerName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            response.Items.Add(_auctionProtoManager.BuildAuctionItemEntry(auctionItem));
        }

        // 3. 封装成功应答返回上游
        return new CenterAuctionListAnswer { Ok = true, ErrorCode = (int)ErrorCode.ErrOk, Resp = response };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）校验并规范化起拍价/一口价/寄售时长，分配拍品 ID 后落库并登记在售缓存。
    */
    public async Task<CenterAuctionSellAnswer> HandleAuctionSellAsync(AuctionActor actor, CenterAuctionSellAsk sellAsk)
    {
        // 1. 获取并懒加载当前区服 AuctionActor 内存态
        var state = actor.StateOrInsert(() => new AuctionActorState());
        await EnsureLoadedAsync(actor.Id.SectorId, state);

        // 2. 规范化起拍价、一口价与有效寄售时长
        var startPrice = Math.Max(1L, sellAsk.StartPrice);
        var buyoutPrice = sellAsk.BuyoutPrice > 0 ? Math.Max(startPrice, sellAsk.BuyoutPrice) : 0L;
        var durationHours = sellAsk.DurationHours is 12 or 24 or 48 ? sellAsk.DurationHours : 24;
        var nowMillis = GameClock.Global.NowMillis;

        // 3. 申请全局唯一拍品 ID 并构造拍品持久化文档
        var auctionId = await _idService.NextAuctionIdAsync();
        var auctionItem = new DbAuctionItem
        {
            AuctionId = auctionId,
            SectorId = actor.Id.SectorId,
            SellerRoleId = sellAsk.RoleId,
            SellerName = sellAsk.RoleName,
            Item = _auctionProtoManager.BuildItemDoc(sellAsk.ItemSnapshot ?? new ItemData()),
            Category = Math.Max(1, sellAsk.Category),
            StartPrice = startPrice,
            CurrentBid = startPrice,
            BuyoutPrice = buyoutPrice,
            Status = DbAuctionItem.StatusActive,
            CreatedAt = nowMillis,
            ExpireAt = nowMillis + durationHours * 3_600_000L
        };

        // 4. 写入 Actor 内存缓存、登记异步脏刷盘并返回上架结果
        state.ActiveItems[auctionId] = auctionItem;
        state.DirtyAuctionItems[auctionId] = auctionItem;

        return new CenterAuctionSellAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new AuctionSellResp
            {
                Code = ErrorCode.ErrOk,
                Item = _auctionProtoManager.BuildAuctionItemEntry(auctionItem)
            }
        };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）串行校验拍品状态，执行一口价即时成交清算或加价竞拍，并通过邮件退还前任出价与发放成交物资。
    */
    public async Task<CenterAuctionBidOrBuyAnswer> HandleAuctionBidOrBuyAsync(AuctionActor actor, CenterAuctionBidOrBuyAsk bidAsk)
    {
        // 1. 获取并懒加载当前区服 AuctionActor 内存态
        var state = actor.StateOrInsert(() => new AuctionActorState());
        await EnsureLoadedAsync(actor.Id.SectorId, state);

        // 2. 校验拍品存在性、非本人自买以及未过期
        var request = bidAsk.Req ?? new AuctionBidOrBuyReq();
        if (!state.ActiveItems.TryGetValue(request.AuctionId, out var auctionItem))
        {
            return new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.AuctionItemNotFound, Message = "拍品不存在或已下架" };
        }
        if (auctionItem.SellerRoleId == bidAsk.RoleId)
        {
            return new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.AuctionCannotBuyOwn, Message = "不能购买自己上架的拍品" };
        }
        if (auctionItem.ExpireAt <= GameClock.Global.NowMillis)
        {
            return new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.AuctionItemNotFound, Message = "拍品已过期" };
        }

        // 3. 处理一口价即时成交分支：退还前任出价、扣税结算、移出在售并双边发邮件
        if (request.Buyout)
        {
            if (auctionItem.BuyoutPrice <= 0L)
            {
                return new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "该拍品不支持一口价" };
            }

            if (auctionItem.BidderRoleId > 0L)
            {
                await SendSettlementMailAsync(
                    auctionItem.BidderRoleId,
                    auctionItem.SectorId,
                    "拍卖竞价被超额退回",
                    $"您竞拍的拍品 #{auctionItem.AuctionId} 已被其他玩家一口价购得，退还竞价钻石。",
                    -(int)CurrencyType.CurrencyDiamond,
                    auctionItem.CurrentBid);
            }

            var taxPct = _globalConfigModule.Current.AuctionTaxPct;
            var sellerIncome = Math.Max(1L, auctionItem.BuyoutPrice * (1000 - taxPct) / 1000);

            auctionItem.Status = DbAuctionItem.StatusSold;
            auctionItem.BidderRoleId = bidAsk.RoleId;
            auctionItem.BidderName = bidAsk.RoleName;
            auctionItem.CurrentBid = auctionItem.BuyoutPrice;
            state.ActiveItems.Remove(auctionItem.AuctionId);
            state.DirtyAuctionItems[auctionItem.AuctionId] = auctionItem;

            await SendSettlementMailAsync(
                bidAsk.RoleId,
                auctionItem.SectorId,
                "拍卖行一口价成交",
                $"恭喜您以 {auctionItem.BuyoutPrice} 钻石购得物品，请查收附件。",
                auctionItem.Item.ItemId,
                auctionItem.Item.Count);

            await SendSettlementMailAsync(
                auctionItem.SellerRoleId,
                auctionItem.SectorId,
                "拍卖行寄售售出",
                $"您上架的拍品 #{auctionItem.AuctionId} 已售出，扣除税费后实得 {sellerIncome} 钻石。",
                -(int)CurrencyType.CurrencyDiamond,
                sellerIncome);

            return new CenterAuctionBidOrBuyAnswer
            {
                Ok = true,
                ErrorCode = (int)ErrorCode.ErrOk,
                ActualCost = auctionItem.BuyoutPrice,
                Resp = new AuctionBidOrBuyResp
                {
                    Code = ErrorCode.ErrOk,
                    AuctionId = auctionItem.AuctionId,
                    DealClosed = true,
                    CurrentBid = auctionItem.BuyoutPrice
                }
            };
        }

        // 4. 处理普通加价竞拍分支：校验最低加价、退还前任出价并落库更新最高出价人
        var minRequiredBid = auctionItem.BidderRoleId > 0L ? auctionItem.CurrentBid + 1 : auctionItem.StartPrice;
        if (request.BidPrice < minRequiredBid)
        {
            return new CenterAuctionBidOrBuyAnswer { Ok = false, ErrorCode = (int)ErrorCode.AuctionBidTooLow, Message = $"最低出价需达到 {minRequiredBid} 钻石" };
        }

        if (auctionItem.BidderRoleId > 0L)
        {
            await SendSettlementMailAsync(
                auctionItem.BidderRoleId,
                auctionItem.SectorId,
                "拍卖行竞价被超越",
                $"您对拍品 #{auctionItem.AuctionId} 的出价已被超越，原竞拍钻石已退回。",
                -(int)CurrencyType.CurrencyDiamond,
                auctionItem.CurrentBid);
        }

        auctionItem.BidderRoleId = bidAsk.RoleId;
        auctionItem.BidderName = bidAsk.RoleName;
        auctionItem.CurrentBid = request.BidPrice;
        state.DirtyAuctionItems[auctionItem.AuctionId] = auctionItem;

        return new CenterAuctionBidOrBuyAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            ActualCost = request.BidPrice,
            Resp = new AuctionBidOrBuyResp
            {
                Code = ErrorCode.ErrOk,
                AuctionId = auctionItem.AuctionId,
                DealClosed = false,
                CurrentBid = request.BidPrice
            }
        };
    }

    /*
    功能：（Center.AuctionActor 邮箱内）校验卖家归属与无竞价条件后撤销拍品、落库更新状态并通过邮件退回物品。
    */
    public async Task<CenterAuctionCancelAnswer> HandleAuctionCancelAsync(AuctionActor actor, CenterAuctionCancelAsk cancelAsk)
    {
        // 1. 获取并懒加载当前区服 AuctionActor 内存态
        var state = actor.StateOrInsert(() => new AuctionActorState());
        await EnsureLoadedAsync(actor.Id.SectorId, state);

        // 2. 校验拍品存在、操作者为卖家本人且尚无他人出价
        var request = cancelAsk.Req ?? new AuctionCancelReq();
        if (!state.ActiveItems.TryGetValue(request.AuctionId, out var auctionItem))
        {
            return new CenterAuctionCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.AuctionItemNotFound, Message = "拍品不存在" };
        }
        if (auctionItem.SellerRoleId != cancelAsk.RoleId)
        {
            return new CenterAuctionCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "仅卖家本人可下架" };
        }
        if (auctionItem.BidderRoleId > 0L)
        {
            return new CenterAuctionCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrInvalidParam, Message = "已有玩家出价的拍品不可下架" };
        }

        // 3. 标记拍品已下架、移出在售缓存并登记异步脏刷盘
        auctionItem.Status = DbAuctionItem.StatusCancelled;
        state.ActiveItems.Remove(auctionItem.AuctionId);
        state.DirtyAuctionItems[auctionItem.AuctionId] = auctionItem;

        // 4. 发送下架退回邮件并返回成功应答
        await SendSettlementMailAsync(
            cancelAsk.RoleId,
            auctionItem.SectorId,
            "拍卖行下架退回",
            $"您主动下架的拍品 #{auctionItem.AuctionId} 已通过邮件退回。",
            auctionItem.Item.ItemId,
            auctionItem.Item.Count);

        return new CenterAuctionCancelAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            Resp = new AuctionCancelResp { Code = ErrorCode.ErrOk, AuctionId = auctionItem.AuctionId }
        };
    }

    /*
    功能：（Center.AuctionActor 邮箱内 -> Center.MailService）委托 MailService 向目标角色 MailActor 派发拍卖清算附件邮件。
    */
    private Task SendSettlementMailAsync(long receiverRoleId, int sectorId, string title, string content, int attachmentItemId, long count)
    {
        var attachments = new List<MailAttachmentDoc>
        {
            new() { ItemId = attachmentItemId, Count = count }
        };
        return _mailService.SendMailAsync(receiverRoleId, sectorId, title, content, "拍卖行清算中心", attachments);
    }

    /*
    功能：（Center.AuctionService 定时任务 -> Center.AuctionActor）周期将脏拍品文档批量异步刷盘。
    */
    public async Task<AuctionFlushAnswer> HandleAuctionFlushAsync(AuctionActor auctionActor, AuctionFlushAsk auctionFlushAsk)
    {
        if (auctionActor.HasState())
        {
            await FlushDirtyToDbAsync(auctionActor.Id.SectorId, auctionActor.MustState());
        }
        return new AuctionFlushAnswer { Ok = true };
    }

    /*
    功能：（Center 优雅停服 -> Center.AuctionActor）强制将全部脏拍品刷盘后关闭 Actor。
    */
    public async Task<AuctionShutdownAnswer> HandleAuctionShutdownAsync(AuctionActor auctionActor, AuctionShutdownAsk auctionShutdownAsk)
    {
        if (auctionActor.HasState())
        {
            await FlushDirtyToDbAsync(auctionActor.Id.SectorId, auctionActor.MustState());
        }
        auctionActor.Close();
        return new AuctionShutdownAnswer { Ok = true };
    }

    /*
    功能：（Center.AuctionActor 邮箱内 -> MongoDB）将当前区服所有脏拍品变更合并为单次 BulkWrite 异步刷盘。
    */
    private static async Task FlushDirtyToDbAsync(int sectorId, AuctionActorState auctionState)
    {
        if (auctionState.DirtyAuctionItems.Count == 0)
        {
            return;
        }

        var writeModels = new List<WriteModel<DbAuctionItem>>(auctionState.DirtyAuctionItems.Count);
        foreach (var dirtyPair in auctionState.DirtyAuctionItems)
        {
            var filterDefinition = Builders<DbAuctionItem>.Filter.Eq(item => item.AuctionId, dirtyPair.Key);
            writeModels.Add(new ReplaceOneModel<DbAuctionItem>(filterDefinition, dirtyPair.Value) { IsUpsert = true });
        }

        try
        {
            await GameDb.Global.DbAuctionItem.Raw.BulkWriteAsync(writeModels, new BulkWriteOptions { IsOrdered = false });
            auctionState.DirtyAuctionItems.Clear();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "AuctionActor({SectorId}) 批量刷盘失败，保留脏标记等待重试 (dirtyCount={DirtyCount})",
                sectorId, auctionState.DirtyAuctionItems.Count);
        }
    }
}
