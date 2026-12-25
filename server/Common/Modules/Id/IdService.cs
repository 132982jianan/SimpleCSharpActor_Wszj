using System.Collections.Concurrent;
using Common.Context;
using Common.Db;
using Common.Mongo;
using Common.Service;

namespace Common.Modules.Id;

/*
 功能：全集群分布式发号对外唯一服务入口（MongoDB 分段预取序列用于 Guild/Auction/Mail/Item/Team/MapInstance，内存 IdGroup 用于 Session/Entity/Chat/Buff）。
 */
public sealed class IdService : IService
{
    private const long DefaultSegmentBatchSize = 1000L;

    private sealed class SequenceSegment
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public long NextValue { get; set; }
        public long LimitValue { get; set; }
    }

    private readonly ConcurrentDictionary<SeqType, SequenceSegment> _sequenceSegments = new();
    private IdGroup _sessionIdGroup = new(1);
    private IdGroup _chatMsgIdGroup = new(2);
    private IdGroup _runtimeEntityIdGroup = new(3);
    private IdGroup _buffInstanceIdGroup = new(4);

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Core;
        }
    }

    /*
     功能：（节点启动生命周期 -> IdService）依据本节点类型与节点 ID 计算唯一节点种子，初始化各类内存瞬态发号器。
     */
    public Task OnAfterInitAsync()
    {
        // 1. 组合 NodeKind 与 NodeId 计算本进程唯一节点种子
        var nodeSeed = (int)NodeContext.Kind * 128 + NodeContext.NodeId.Id;

        // 2. 为会话、聊天、场景实体与 Buff 分配互不重叠的 IdGroup 种子段
        _sessionIdGroup = new IdGroup(nodeSeed & 0x1FF);
        _chatMsgIdGroup = new IdGroup((nodeSeed + 256) & 0x3FF);
        _runtimeEntityIdGroup = new IdGroup((nodeSeed + 512) & 0x3FF);
        _buffInstanceIdGroup = new IdGroup((nodeSeed + 768) & 0x3FF);
        return Task.CompletedTask;
    }

    /*
     功能：（本节点网关/会话层 -> IdService）无锁生成本节点唯一网络会话 ID。
     */
    public long NextSessionId()
    {
        return _sessionIdGroup.NextId();
    }

    /*
     功能：（本节点聊天业务 -> IdService）无锁生成全局唯一聊天消息 UID。
     */
    public long NextChatMsgUid()
    {
        return _chatMsgIdGroup.NextId();
    }

    /*
     功能：（本节点场景/战斗业务 -> IdService）无锁生成场景运行时实体唯一 ID。
     */
    public long NextRuntimeEntityId()
    {
        return _runtimeEntityIdGroup.NextId();
    }

    /*
     功能：（本节点战斗 Buff 系统 -> IdService）无锁生成 Buff 实例唯一 ID。
     */
    public long NextBuffInstanceId()
    {
        return _buffInstanceIdGroup.NextId();
    }

    /*
     功能：（Game 创角流程 -> IdService -> MongoDB）原子自增全局角色序列号并结合大区编码合成唯一 RoleId。
     */
    public async Task<long> NextRoleIdAsync()
    {
        // 1. 从共享库原子递增获取全局角色序列号
        var sequenceValue = await NextGlobalSeqAsync(SeqType.Role);

        // 2. 结合全局大区编码生成最终角色 ID
        return PlayerId.GenPlayerId(sequenceValue, GlobalDb.AreaCode).Raw;
    }

    /*
     功能：（Center 公会业务 -> IdService）从内存分段序列分配全局唯一公会 ID。
     */
    public Task<long> NextGuildIdAsync()
    {
        return NextSegmentedSeqAsync(SeqType.Guild, DefaultSegmentBatchSize);
    }

    /*
     功能：（Center 拍卖行业务 -> IdService）从内存分段序列分配全局唯一拍品 ID。
     */
    public Task<long> NextAuctionIdAsync()
    {
        return NextSegmentedSeqAsync(SeqType.AuctionItem, DefaultSegmentBatchSize);
    }

    /*
     功能：（Center 邮件业务 -> IdService）从内存分段序列分配全局唯一邮件 ID。
     */
    public Task<long> NextMailIdAsync()
    {
        return NextSegmentedSeqAsync(SeqType.Mail, DefaultSegmentBatchSize);
    }

    /*
     功能：（Game 背包/装备业务 -> IdService）从内存分段序列分配全局唯一道具实例 UID。
     */
    public Task<long> NextItemUidAsync()
    {
        return NextSegmentedSeqAsync(SeqType.ItemUid, DefaultSegmentBatchSize);
    }

    /*
     功能：（Center 组队业务 -> IdService）从内存分段序列分配全局唯一队伍 ID。
     */
    public Task<long> NextTeamIdAsync()
    {
        return NextSegmentedSeqAsync(SeqType.Team, DefaultSegmentBatchSize);
    }

    /*
     功能：（Game/CrossGame 场景业务 -> IdService）从内存分段序列分配全局唯一动态副本实例 ID。
     */
    public Task<long> NextMapInstanceIdAsync()
    {
        return NextSegmentedSeqAsync(SeqType.MapInstance, DefaultSegmentBatchSize);
    }

    /*
     功能：（IdService 内部 -> MongoDB）从内存分段缓冲中分配序列号，仅在号段耗尽时向共享库批量预取一段序号。
     */
    private async Task<long> NextSegmentedSeqAsync(SeqType seqType, long batchSize)
    {
        var sequenceSegment = _sequenceSegments.GetOrAdd(seqType, static _ => new SequenceSegment());
        await sequenceSegment.Gate.WaitAsync();
        try
        {
            if (sequenceSegment.NextValue <= 0L || sequenceSegment.NextValue > sequenceSegment.LimitValue)
            {
                var updatedGlobal = await GameDb.Global.DbGlobal.IncAsync(DbGlobal.FixedId, seqType.FieldPath(), batchSize);
                var sequenceEnd = updatedGlobal.Seq.TryGetValue(seqType.Key(), out var sequenceValue) ? sequenceValue : batchSize;
                sequenceSegment.LimitValue = sequenceEnd;
                sequenceSegment.NextValue = sequenceEnd - batchSize + 1L;
            }
            var allocatedId = sequenceSegment.NextValue;
            sequenceSegment.NextValue++;
            return allocatedId;
        }
        finally
        {
            sequenceSegment.Gate.Release();
        }
    }

    /*
     功能：（IdService 内部 -> MongoDB）对共享库 DbGlobal 指定序列字段执行原子自增并返回最新序号。
     */
    private static async Task<long> NextGlobalSeqAsync(SeqType seqType)
    {
        // 1. 对 DbGlobal 主文档对应序列字段执行原子 +1
        var updatedGlobal = await GameDb.Global.DbGlobal.IncAsync(DbGlobal.FixedId, seqType.FieldPath(), 1);

        // 2. 提取并返回递增后的最新序列值
        return updatedGlobal.Seq.TryGetValue(seqType.Key(), out var sequenceValue) ? sequenceValue : 1;
    }
}
