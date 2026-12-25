namespace Game.Modules.Transfer.Model;

/// <summary>目标服待消费的一次性切服令牌记录（TTL 30 秒，仅存轻量路由元数据）</summary>
public sealed class PendingTransferRecord
{
    public string TransferToken { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string LoginName { get; set; } = string.Empty;
    public long RoleId { get; set; }
    public int SectorId { get; set; }
    public long TransferEpoch { get; set; }
    public int TargetMapId { get; set; }
    public long TargetMapInstanceId { get; set; }
    public int TargetLineId { get; set; }
    public float SpawnX { get; set; }
    public float SpawnY { get; set; }
    public float SpawnZ { get; set; }
    public string ReservationToken { get; set; } = string.Empty;
    public long ExpireAtRealMillis { get; set; }
}
