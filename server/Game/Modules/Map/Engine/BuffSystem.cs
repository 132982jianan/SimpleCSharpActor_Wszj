using cfg;
using Proto;

namespace Game.Modules.Map.Engine;

/// <summary>Buff 移除原因枚举（用于区分 Timeout 到期引爆 vs Dispel 驱散免爆）</summary>
public enum BuffRemoveReason
{
    Timeout,
    Dispel,
    Manual,
    Overlay,
    Death,
    MaxLayer
}

/// <summary>单个运行时 Buff 实例</summary>
public sealed class BuffInstance
{
    public long InstanceId { get; init; }
    public BuffConfig Config { get; init; } = null!;
    public long CasterEntityId { get; init; }
    public int Layer { get; set; } = 1;
    public long ExpireAtMillis { get; set; }
    public long NextTickAtMillis { get; set; }
    public List<Action> RevertCallbacks { get; } = new();

    public BuffViewEntry ToProto()
    {
        return new BuffViewEntry
        {
            InstanceId = InstanceId,
            BuffConfigId = Config.Id,
            Layer = Layer,
            ExpireAtMillis = ExpireAtMillis,
            CasterEntityId = CasterEntityId
        };
    }
}

/// <summary>护盾吸收条目（按到期时间升序优先消耗，碎裂时自动移除所属 Buff）</summary>
public sealed class ShieldEntry
{
    public long BuffInstanceId { get; init; }
    public int RemainingAmount { get; set; }
    public long ExpireAtMillis { get; init; }
}

/// <summary>战斗事件触发监听句柄</summary>
public sealed class CombatTriggerEntry
{
    public long BuffInstanceId { get; init; }
    public string EventType { get; init; } = string.Empty;
    public int ChancePct { get; init; }
    public int InternalCdMs { get; init; }
    public int SkillIdFilter { get; init; }
    public List<int> TriggerEffectIds { get; init; } = new();
    public long NextReadyAtMillis { get; set; }
}

/// <summary>实体 Buff 容器（完整管理叠层重算、互斥/覆盖、护盾吸收、周期跳伤、到期引爆与长效持久化）</summary>
public sealed class BuffContainer
{
    public List<BuffInstance> Buffs { get; } = new();
    public List<ShieldEntry> Shields { get; } = new();
    public List<CombatTriggerEntry> Triggers { get; } = new();

    public int TotalShield
    {
        get
        {
            var sum = 0;
            foreach (var shieldEntry in Shields)
            {
                sum += shieldEntry.RemainingAmount;
            }
            return sum;
        }
    }

    public bool HasBuff(int buffConfigId)
    {
        return Buffs.Any(buff => buff.Config.Id == buffConfigId);
    }

    public int GetTotalLayers(IReadOnlyCollection<int> buffIds)
    {
        var sum = 0;
        foreach (var buff in Buffs)
        {
            if (buffIds.Contains(buff.Config.Id))
            {
                sum += buff.Layer;
            }
        }
        return sum;
    }

    public List<int> ExportPersistentBuffIds()
    {
        return Buffs
            .Where(buff => buff.Config.IsSave)
            .Select(buff => buff.Config.Id)
            .Distinct()
            .ToList();
    }
}
