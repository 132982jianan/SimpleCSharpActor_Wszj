using System.Collections.Concurrent;
using Common.Context;
using Common.Db;
using Common.Di;
using Common.Mongo;
using Common.Rpc;
using Game.Modules.Transfer.Model;
using MongoDB.Driver;
using Proto;
using Rpc;

namespace Game.Modules.Transfer.Manager;

/*
 功能：单 MongoDB 极简直连切服令牌管理器，负责目标服待切入记录登记、一次性核销以及 30 秒超时未消费的账号占位自愈释放。
 */
public sealed class TransferManager
{
    private const long TransferTokenTtlMillis = 30_000L;

    [Inject] private Cluster _cluster = null!;

    private readonly ConcurrentDictionary<string, PendingTransferRecord> _pendingByToken = new(StringComparer.Ordinal);
    private CancellationTokenSource? _cleanupCancellationSource;

    /*
     功能：（GameStart -> Game.TransferManager）启动后台定时任务，每 5 秒扫描并自愈清理已超时的切服令牌与账号占位。
     */
    public void StartCleanupTimer()
    {
        // 1. 初始化取消令牌源并启动后台循环任务
        _cleanupCancellationSource = new CancellationTokenSource();
        var cancellationToken = _cleanupCancellationSource.Token;
        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // 2. 间隔 5 秒执行一次过期令牌扫描与占位自愈
                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                    await CleanExpiredTransfersAsync();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception)
                {
                    Serilog.Log.Warning(exception, "清理过期切服令牌异常");
                }
            }
        }, cancellationToken);
    }

    /*
     功能：（GameStart -> Game.TransferManager）取消后台过期切服令牌清理循环。
     */
    public void StopCleanupTimer()
    {
        _cleanupCancellationSource?.Cancel();
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.TransferManager）为即将切入本节点的玩家生成一次性切服令牌、登记目标场景与出生点信息，并返回目标服公网 WS 地址。
     */
    public GamePrepareTransferInAnswer PrepareTransferIn(GamePrepareTransferInAsk prepareAsk)
    {
        // 1. 生成一次性切服令牌并计算 30 秒有效期截止时间
        var token = Guid.NewGuid().ToString("N");
        var nowRealMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // 2. 构造并缓存待切入上下文记录
        var record = new PendingTransferRecord
        {
            TransferToken = token,
            AccountId = prepareAsk.AccountId,
            LoginName = prepareAsk.LoginName,
            RoleId = prepareAsk.RoleId,
            SectorId = prepareAsk.SectorId,
            TransferEpoch = prepareAsk.TransferEpoch,
            TargetMapId = prepareAsk.TargetMapId,
            TargetMapInstanceId = prepareAsk.TargetMapInstanceId,
            TargetLineId = prepareAsk.TargetLineId,
            SpawnX = prepareAsk.SpawnX,
            SpawnY = prepareAsk.SpawnY,
            SpawnZ = prepareAsk.SpawnZ,
            ReservationToken = prepareAsk.ReservationToken,
            ExpireAtRealMillis = nowRealMillis + TransferTokenTtlMillis
        };
        _pendingByToken[token] = record;

        // 3. 返回切服令牌与本节点对外 WS 连接地址给源服
        return new GamePrepareTransferInAnswer
        {
            Ok = true,
            ErrorCode = (int)ErrorCode.ErrOk,
            TransferToken = token,
            TargetWsUrl = NodeContext.SelfNodeInfo.PublicWsUrl
        };
    }

    /*
     功能：（Game.SessionActor -> Game.TransferManager）原子移除并校验客户端直连提交的切服令牌，验证角色归属与有效期后返回待切入记录。
     */
    public PendingTransferRecord? TryConsumeToken(string transferToken, long roleId)
    {
        // 1. 校验令牌非空并从内存表原子弹出（确保严格一次性消费）
        if (string.IsNullOrWhiteSpace(transferToken))
        {
            return null;
        }
        if (!_pendingByToken.TryRemove(transferToken, out var record))
        {
            return null;
        }

        // 2. 校验角色编号匹配且未超过 30 秒有效期
        var nowRealMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (record.RoleId != roleId || record.ExpireAtRealMillis < nowRealMillis)
        {
            return null;
        }
        return record;
    }

    /*
     功能：（Game.TransferManager 后台任务 -> MongoDB / Center）扫描超时未消费的切服记录，条件原子释放 DbAccount 的 Transferring 占位并通知 Center 清理在线路由。
     */
    private async Task CleanExpiredTransfersAsync()
    {
        var nowRealMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var pair in _pendingByToken)
        {
            // 1. 跳过尚未过期的令牌并原子移除已过期记录
            if (pair.Value.ExpireAtRealMillis >= nowRealMillis)
            {
                continue;
            }
            if (!_pendingByToken.TryRemove(pair.Key, out var expired))
            {
                continue;
            }

            // 2. 条件原子释放未完成切服的账号占位，避免玩家断网卡死
            var filter = Builders<DbAccount>.Filter.Where(account =>
                account.AccountId == expired.AccountId
                && account.TransferState == DbAccount.TransferStateTransferring
                && account.TransferEpoch == expired.TransferEpoch);
            var update = Builders<DbAccount>.Update
                .Set(account => account.GameNodeId, (int?)null)
                .Set(account => account.TransferState, DbAccount.TransferStateNone)
                .Set(account => account.TargetNodeId, (int?)null)
                .Set(account => account.TransferExpireAt, (DateTime?)null);
            await GameDb.Global.DbAccount.Raw.UpdateOneAsync(filter, update);

            // 3. 通知 Center 移除该角色的在线路由状态并输出自愈日志
            _cluster.PostCenter((centerRpcClient, callOptions) =>
                centerRpcClient.PlayerOfflineAsync(new CenterPlayerOfflineAsk
                {
                    RoleId = expired.RoleId,
                    FromNodeId = 0
                }, callOptions));

            Serilog.Log.Information("清理超时未消费切服令牌并释放占位: accountId={AccountId}, roleId={RoleId}, epoch={Epoch}",
                expired.AccountId, expired.RoleId, expired.TransferEpoch);
        }
    }
}
