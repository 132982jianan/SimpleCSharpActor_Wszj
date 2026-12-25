namespace Game.Modules.Map.Engine;

/// <summary>分层数值属性枚举（与 Luban EffectConfig / TalentConfig 对齐）</summary>
public enum NumericType
{
    HpMax = 1,
    MpMax = 2,
    StaminaMax = 3,
    Attack = 11,
    MagicAttack = 12,
    ArmorP = 13,
    ArmorM = 14,
    ArmorPenPct = 15,
    HitRate = 21,
    DodgeRate = 22,
    CritRate = 23,
    CritDamage = 24,
    BackAtkBonusPct = 25,
    DmgIncPct = 31,
    DmgRedPct = 32,
    HealIncPct = 33,
    HealRecvPct = 34,
    LifestealPct = 35,
    ReflectPct = 36,
    MoveSpeed = 41,
    CdrPct = 42,

    // 状态控制位（引用计数 > 0 生效）
    StateStun = 101,
    StateSilence = 102,
    StateRoot = 103,
    StateDisarm = 104,
    StateSuperArmor = 105,
    StateInvincible = 106,
    StateDodgeIframe = 107,
    StateTaunt = 108,
    StateStealth = 109
}

/// <summary>数值修饰层级</summary>
public enum NumericLayer
{
    Base,
    Add,
    Pct,
    FinalAdd,
    FinalPct
}

/// <summary>五层数值容器（Base/Add/Pct/FinalAdd/FinalPct -> Final，支持可回滚修改与引用计数控场状态位）</summary>
public sealed class NumericContainer
{
    private sealed class NumericSlot
    {
        public long Base;
        public long Add;
        public long Pct;
        public long FinalAdd;
        public long FinalPct;
        public long Final;

        public void Recalculate()
        {
            var step1 = (Base + Add) * (1000L + Pct) / 1000L;
            Final = (step1 + FinalAdd) * (1000L + FinalPct) / 1000L;
        }
    }

    private readonly Dictionary<NumericType, NumericSlot> _slots = new();
    private readonly Dictionary<NumericType, int> _stateRefCounts = new();

    public void SetBase(NumericType numericType, long value)
    {
        var slot = GetOrCreateSlot(numericType);
        slot.Base = value;
        slot.Recalculate();
    }

    public Action ModifyLayer(NumericType numericType, NumericLayer layer, long delta)
    {
        var slot = GetOrCreateSlot(numericType);
        ApplyDelta(slot, layer, delta);
        return () =>
        {
            ApplyDelta(slot, layer, -delta);
        };
    }

    public Action ModifyStateFlag(NumericType stateType, int deltaCount)
    {
        _stateRefCounts.TryGetValue(stateType, out var current);
        _stateRefCounts[stateType] = Math.Max(0, current + deltaCount);
        return () =>
        {
            _stateRefCounts.TryGetValue(stateType, out var nowCount);
            _stateRefCounts[stateType] = Math.Max(0, nowCount - deltaCount);
        };
    }

    public long GetFinal(NumericType numericType)
    {
        return _slots.TryGetValue(numericType, out var slot) ? slot.Final : 0L;
    }

    public bool HasState(NumericType stateType)
    {
        return _stateRefCounts.TryGetValue(stateType, out var count) && count > 0;
    }

    public int ComputeStateFlagsMask()
    {
        var mask = 0;
        if (HasState(NumericType.StateStun)) mask |= 1 << 0;
        if (HasState(NumericType.StateSilence)) mask |= 1 << 1;
        if (HasState(NumericType.StateRoot)) mask |= 1 << 2;
        if (HasState(NumericType.StateDisarm)) mask |= 1 << 3;
        if (HasState(NumericType.StateSuperArmor)) mask |= 1 << 4;
        if (HasState(NumericType.StateInvincible)) mask |= 1 << 5;
        if (HasState(NumericType.StateDodgeIframe)) mask |= 1 << 6;
        if (HasState(NumericType.StateTaunt)) mask |= 1 << 7;
        if (HasState(NumericType.StateStealth)) mask |= 1 << 8;
        return mask;
    }

    public Dictionary<int, long> ExportSnapshot()
    {
        var snapshot = new Dictionary<int, long>(_slots.Count);
        foreach (var pair in _slots)
        {
            snapshot[(int)pair.Key] = pair.Value.Final;
        }
        return snapshot;
    }

    public static bool TryParseNumericType(string rawName, out NumericType numericType)
    {
        switch (rawName.Trim().ToUpperInvariant())
        {
            case "HP_MAX": numericType = NumericType.HpMax; return true;
            case "MP_MAX": numericType = NumericType.MpMax; return true;
            case "STAMINA_MAX": numericType = NumericType.StaminaMax; return true;
            case "ATTACK": numericType = NumericType.Attack; return true;
            case "MAGIC_ATTACK": numericType = NumericType.MagicAttack; return true;
            case "ARMOR_P": numericType = NumericType.ArmorP; return true;
            case "ARMOR_M": numericType = NumericType.ArmorM; return true;
            case "ARMOR_PEN_PCT": numericType = NumericType.ArmorPenPct; return true;
            case "HIT_RATE": numericType = NumericType.HitRate; return true;
            case "DODGE_RATE": numericType = NumericType.DodgeRate; return true;
            case "CRIT_RATE": numericType = NumericType.CritRate; return true;
            case "CRIT_DAMAGE": numericType = NumericType.CritDamage; return true;
            case "BACK_ATK_BONUS_PCT": numericType = NumericType.BackAtkBonusPct; return true;
            case "DMG_INC_PCT": numericType = NumericType.DmgIncPct; return true;
            case "DMG_RED_PCT": numericType = NumericType.DmgRedPct; return true;
            case "HEAL_INC_PCT": numericType = NumericType.HealIncPct; return true;
            case "HEAL_RECV_PCT": numericType = NumericType.HealRecvPct; return true;
            case "LIFESTEAL_PCT": numericType = NumericType.LifestealPct; return true;
            case "REFLECT_PCT": numericType = NumericType.ReflectPct; return true;
            case "MOVE_SPEED": numericType = NumericType.MoveSpeed; return true;
            case "CDR_PCT": numericType = NumericType.CdrPct; return true;
            case "STATE_STUN": numericType = NumericType.StateStun; return true;
            case "STATE_SILENCE": numericType = NumericType.StateSilence; return true;
            case "STATE_ROOT": numericType = NumericType.StateRoot; return true;
            case "STATE_DISARM": numericType = NumericType.StateDisarm; return true;
            case "STATE_SUPER_ARMOR": numericType = NumericType.StateSuperArmor; return true;
            case "STATE_INVINCIBLE": numericType = NumericType.StateInvincible; return true;
            case "STATE_DODGE_IFRAME": numericType = NumericType.StateDodgeIframe; return true;
            case "STATE_TAUNT": numericType = NumericType.StateTaunt; return true;
            case "STATE_STEALTH": numericType = NumericType.StateStealth; return true;
            default: numericType = default; return false;
        }
    }

    private NumericSlot GetOrCreateSlot(NumericType numericType)
    {
        if (!_slots.TryGetValue(numericType, out var slot))
        {
            slot = new NumericSlot();
            _slots[numericType] = slot;
        }
        return slot;
    }

    private static void ApplyDelta(NumericSlot slot, NumericLayer layer, long delta)
    {
        switch (layer)
        {
            case NumericLayer.Base:
                slot.Base += delta;
                break;
            case NumericLayer.Add:
                slot.Add += delta;
                break;
            case NumericLayer.Pct:
                slot.Pct += delta;
                break;
            case NumericLayer.FinalAdd:
                slot.FinalAdd += delta;
                break;
            case NumericLayer.FinalPct:
                slot.FinalPct += delta;
                break;
        }
        slot.Recalculate();
    }
}
