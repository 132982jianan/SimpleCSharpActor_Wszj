using Proto;

namespace Game.Modules.Map.Engine;

/// <summary>场景内统一实体模型（覆盖玩家、怪物/Boss/木桩、召唤物/宠物、地面掉落物）</summary>
public sealed class MapEntity
{
    public long EntityId { get; init; }
    public MapEntityType EntityType { get; init; }
    public int ConfigId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Level { get; set; } = 1;
    public int SectorId { get; set; }
    public long GuildId { get; set; }
    public long TeamId { get; set; }
    public long OwnerEntityId { get; set; }

    // 3D 位置与朝向
    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }
    public float Yaw { get; set; }
    public float SpawnX { get; set; }
    public float SpawnZ { get; set; }

    // 实时资源与外观
    public int Hp { get; set; }
    public int Mp { get; set; }
    public int Stamina { get; set; } = 100;
    public bool IsDead { get; set; }
    public int PkMode { get; set; }
    public int EvilValue { get; set; }
    public int TitleId { get; set; }
    public int FashionId { get; set; }
    public int WingLevel { get; set; }
    public int MountId { get; set; }
    public bool Mounted { get; set; }

    // 四层战斗状态
    public NumericContainer Numerics { get; } = new();
    public BuffContainer Buffs { get; } = new();
    public Dictionary<int, int> LearnedSkills { get; } = new();
    public Dictionary<int, long> SkillCooldowns { get; } = new();
    public Dictionary<int, (int Charges, long NextChargeAtMillis)> SkillCharges { get; } = new();
    public Dictionary<int, (int NextSkillId, long ExpireAtMillis)> ComboWindows { get; } = new();
    public long ActiveCastTaskId { get; set; }
    public long ActiveChannelTaskId { get; set; }
    public long DodgeReadyAtMillis { get; set; }
    public long LastMoveTimeMillis { get; set; }

    // 怪物 AI、仇恨表、Boss 伤害统计与掉落物专属字段
    public bool IsBoss { get; set; }
    public bool IsDummy { get; set; }
    public Dictionary<long, long> ThreatTable { get; } = new();
    public Dictionary<long, long> BossDamageStats { get; } = new();
    public long NextAiThinkAtMillis { get; set; }
    public long RespawnAtMillis { get; set; }
    public long ExpireAtMillis { get; set; }
    public int DropItemId { get; set; }
    public int DropCount { get; set; }
    public long DropProtectUntilMillis { get; set; }
    public long TauntTargetEntityId { get; set; }

    public int MaxHp
    {
        get
        {
            return (int)Math.Max(1L, Numerics.GetFinal(NumericType.HpMax));
        }
    }

    public int MaxMp
    {
        get
        {
            return (int)Math.Max(0L, Numerics.GetFinal(NumericType.MpMax));
        }
    }

    public int MoveSpeedCmPerSec
    {
        get
        {
            var baseSpeed = (int)Math.Max(100L, Numerics.GetFinal(NumericType.MoveSpeed));
            return Mounted ? baseSpeed + 220 : baseSpeed;
        }
    }

    public MapEntityBrief ToBrief()
    {
        return new MapEntityBrief
        {
            EntityId = EntityId,
            EntityType = (int)EntityType,
            ConfigId = ConfigId,
            Name = Name,
            Level = Level,
            Pos = new Vector3Proto { X = PosX, Y = PosY, Z = PosZ },
            Yaw = Yaw,
            Hp = Hp,
            MaxHp = MaxHp,
            Mp = Mp,
            MaxMp = MaxMp,
            Shield = Buffs.TotalShield,
            MoveSpeed = MoveSpeedCmPerSec,
            StateFlags = Numerics.ComputeStateFlagsMask(),
            OwnerId = OwnerEntityId,
            SectorId = SectorId,
            TitleId = TitleId,
            FashionId = FashionId,
            WingLevel = WingLevel,
            MountId = Mounted ? MountId : 0,
            PkMode = PkMode,
            EvilValue = EvilValue,
            DropCount = DropCount
        };
    }
}

/// <summary>地面持续区域或触发陷阱</summary>
public sealed class ActiveSceneZone
{
    public long ZoneId { get; init; }
    public long CasterEntityId { get; init; }
    public int SkillId { get; init; }
    public bool IsTrap { get; init; }
    public bool FollowCaster { get; init; }
    public float PosX { get; set; }
    public float PosZ { get; set; }
    public float TriggerRadius { get; init; }
    public float EffectRadius { get; init; }
    public int IntervalMs { get; init; }
    public long ArmedAtMillis { get; init; }
    public long NextTickAtMillis { get; set; }
    public long ExpireAtMillis { get; init; }
    public bool TargetAlly { get; init; }
    public List<int> EffectIds { get; init; } = new();
    public List<int> BuffIds { get; init; } = new();
}
