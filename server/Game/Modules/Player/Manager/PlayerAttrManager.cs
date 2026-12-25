using Common.Db;
using Common.Di;
using Common.Modules.Config;
using Game.Modules.Map.Engine;

namespace Game.Modules.Player.Manager;

/*
 功能：角色全养成模块统一基础属性重算与综合战力评估管理器（Game.PlayerActor 邮箱内），汇总职业、等级、装备、强化、精炼、宝石、套装、天赋与养成图鉴属性并生成基础属性快照。
 */
public sealed class PlayerAttrManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;

    /*
     功能：（Game.PlayerActor 邮箱内）重算角色全部基础战斗属性、刷新血蓝上限与综合战力，返回供 MapActor 同步的基础属性快照字典。
     */
    public Dictionary<int, long> RecalculateBaseAttrs(DbRole role)
    {
        // 1. 读取职业基础属性模板并初始化各项战斗属性累加器
        var tables = _mmoConfigModule.Tables;
        var professionConfig = tables.TbProfessionConfig.GetOrDefault(role.Profession) ?? tables.TbProfessionConfig.DataList[0];

        long hpMax = professionConfig.BaseHp;
        long mpMax = professionConfig.BaseMp;
        long atk = professionConfig.BaseAttack;
        long matk = professionConfig.BaseMagicAttack;
        long armorP = professionConfig.BaseArmorP;
        long armorM = professionConfig.BaseArmorM;
        long critRate = professionConfig.BaseCritRate;
        long critDamage = 750L;
        long dodgeRate = 80L;
        long moveSpeed = professionConfig.MoveSpeed;
        long lifestealPct = 0L;
        long armorPenPct = 0L;
        long healIncPct = 0L;
        long cdrPct = 0L;

        // 2. 叠加角色等级成长属性
        var levelConfig = tables.TbRoleLevelConfig.DataList.LastOrDefault(item => item.Level <= role.Level);
        if (levelConfig is not null)
        {
            hpMax += levelConfig.HpAdd + (role.Level - levelConfig.Level) * 140L;
            mpMax += levelConfig.MpAdd + (role.Level - levelConfig.Level) * 35L;
            atk += levelConfig.AtkAdd + (role.Level - levelConfig.Level) * 18L;
            matk += levelConfig.MatkAdd + (role.Level - levelConfig.Level) * 18L;
            armorP += levelConfig.ArmorPAdd + (role.Level - levelConfig.Level) * 9L;
            armorM += levelConfig.ArmorMAdd + (role.Level - levelConfig.Level) * 9L;
        }

        // 3. 叠加装备基础值、部位强化、精炼倍率、镶嵌宝石与套装件数加成
        var suitCounts = new Dictionary<int, int>();
        foreach (var equipSlot in role.EquipSlots)
        {
            // 部位强化（无损继承）
            hpMax += equipSlot.EnhanceLevel * 60L;
            atk += equipSlot.EnhanceLevel * 12L;
            matk += equipSlot.EnhanceLevel * 12L;
            armorP += equipSlot.EnhanceLevel * 8L;
            armorM += equipSlot.EnhanceLevel * 8L;

            if (equipSlot.Equip is not null)
            {
                var equipCfg = tables.TbEquipConfig.GetOrDefault(equipSlot.Equip.ItemId);
                if (equipCfg is not null)
                {
                    var refineFactor = 1.0 + equipSlot.Equip.RefineLevel * 0.12;
                    hpMax += (long)(equipCfg.HpBonus * refineFactor);
                    atk += (long)(equipCfg.AtkBonus * refineFactor);
                    matk += (long)(equipCfg.MatkBonus * refineFactor);
                    armorP += (long)(equipCfg.ArmorPBonus * refineFactor);
                    armorM += (long)(equipCfg.ArmorMBonus * refineFactor);
                    if (equipCfg.SuitId > 0)
                    {
                        suitCounts.TryGetValue(equipCfg.SuitId, out var count);
                        suitCounts[equipCfg.SuitId] = count + 1;
                    }
                }
            }

            foreach (var gemItemId in equipSlot.GemIds)
            {
                if (gemItemId <= 0)
                {
                    continue;
                }
                var gemCfg = tables.TbItemConfig.GetOrDefault(gemItemId);
                if (gemCfg is null)
                {
                    continue;
                }
                if (gemItemId == 2101)
                {
                    atk += gemCfg.UseParam;
                    matk += gemCfg.UseParam;
                }
                else if (gemItemId == 2102)
                {
                    hpMax += gemCfg.UseParam;
                }
                else if (gemItemId == 2103)
                {
                    armorP += gemCfg.UseParam;
                    armorM += gemCfg.UseParam;
                }
            }
        }
        foreach (var suitPair in suitCounts)
        {
            if (suitPair.Value >= 2)
            {
                hpMax += 400L * suitPair.Key;
                atk += 60L * suitPair.Key;
                matk += 60L * suitPair.Key;
            }
        }

        // 4. 叠加职业天赋专精属性加成
        foreach (var talentPair in role.Talents)
        {
            if (!int.TryParse(talentPair.Key, out var talentId) || talentPair.Value <= 0)
            {
                continue;
            }
            var talentCfg = tables.TbTalentConfig.GetOrDefault(talentId);
            if (talentCfg is null)
            {
                continue;
            }
            var bonus = (long)talentCfg.ValuePerRank * talentPair.Value;
            switch (talentCfg.AttrKey.ToUpperInvariant())
            {
                case "HP_MAX": hpMax += bonus; break;
                case "MP_MAX": mpMax += bonus; break;
                case "ATTACK": atk += bonus; break;
                case "MAGIC_ATTACK": matk += bonus; break;
                case "ARMOR_P": armorP += bonus; break;
                case "CRIT_RATE": critRate += bonus; break;
                case "CRIT_DAMAGE": critDamage += bonus; break;
                case "DODGE_RATE": dodgeRate += bonus; break;
                case "MOVE_SPEED": moveSpeed += bonus; break;
                case "LIFESTEAL_PCT": lifestealPct += bonus; break;
                case "ARMOR_PEN_PCT": armorPenPct += bonus; break;
                case "HEAL_INC_PCT": healIncPct += bonus; break;
                case "CDR_PCT": cdrPct += bonus; break;
            }
        }

        // 5. 叠加宠物、坐骑、翅膀、神器、时装与称号图鉴养成属性
        foreach (var pet in role.Pets)
        {
            var growthCfg = tables.TbGrowthConfig.GetOrDefault(pet.PetId);
            if (growthCfg is not null)
            {
                var scale = pet.Level + (pet.Star - 1) * 3;
                hpMax += growthCfg.HpBonus * scale;
                atk += growthCfg.AtkBonus * scale;
                matk += growthCfg.AtkBonus * scale;
                armorP += growthCfg.ArmorBonus * scale;
                armorM += growthCfg.ArmorBonus * scale;
            }
        }
        var mountCfg = tables.TbGrowthConfig.GetOrDefault(role.MountId);
        if (mountCfg is not null)
        {
            hpMax += mountCfg.HpBonus * role.MountLevel;
            atk += mountCfg.AtkBonus * role.MountLevel;
            matk += mountCfg.AtkBonus * role.MountLevel;
            armorP += mountCfg.ArmorBonus * role.MountLevel;
            armorM += mountCfg.ArmorBonus * role.MountLevel;
        }
        var wingCfg = tables.TbGrowthConfig.GetOrDefault(301);
        if (wingCfg is not null)
        {
            hpMax += wingCfg.HpBonus * role.WingLevel;
            atk += wingCfg.AtkBonus * role.WingLevel;
            matk += wingCfg.AtkBonus * role.WingLevel;
            armorP += wingCfg.ArmorBonus * role.WingLevel;
            armorM += wingCfg.ArmorBonus * role.WingLevel;
        }
        foreach (var artPair in role.ArtifactLevels)
        {
            if (int.TryParse(artPair.Key, out var artId) && tables.TbGrowthConfig.GetOrDefault(artId) is { } artCfg)
            {
                hpMax += artCfg.HpBonus * artPair.Value;
                atk += artCfg.AtkBonus * artPair.Value;
                matk += artCfg.AtkBonus * artPair.Value;
                armorP += artCfg.ArmorBonus * artPair.Value;
                armorM += artCfg.ArmorBonus * artPair.Value;
            }
        }
        foreach (var fashionId in role.UnlockedFashions)
        {
            if (tables.TbGrowthConfig.GetOrDefault(fashionId) is { } fashionCfg)
            {
                hpMax += fashionCfg.HpBonus;
                atk += fashionCfg.AtkBonus;
                matk += fashionCfg.AtkBonus;
                armorP += fashionCfg.ArmorBonus;
                armorM += fashionCfg.ArmorBonus;
            }
        }
        foreach (var titleId in role.UnlockedTitles)
        {
            if (tables.TbGrowthConfig.GetOrDefault(titleId) is { } titleCfg)
            {
                hpMax += titleCfg.HpBonus;
                atk += titleCfg.AtkBonus;
                matk += titleCfg.AtkBonus;
                armorP += titleCfg.ArmorBonus;
                armorM += titleCfg.ArmorBonus;
            }
        }

        // 6. 回写角色最大血蓝、裁剪当前血蓝、重算综合战力并输出全量属性快照字典
        role.MaxHp = (int)Math.Max(100L, hpMax);
        role.MaxMp = (int)Math.Max(100L, mpMax);
        role.Hp = role.Hp <= 0 ? role.MaxHp : Math.Min(role.Hp, role.MaxHp);
        role.Mp = Math.Min(role.Mp, role.MaxMp);
        role.CombatPower = hpMax / 5L + Math.Max(atk, matk) * 8L + (armorP + armorM) * 4L + critRate * 2L + role.Level * 120L;

        return new Dictionary<int, long>
        {
            [(int)NumericType.HpMax] = hpMax,
            [(int)NumericType.MpMax] = mpMax,
            [(int)NumericType.Attack] = atk,
            [(int)NumericType.MagicAttack] = matk,
            [(int)NumericType.ArmorP] = armorP,
            [(int)NumericType.ArmorM] = armorM,
            [(int)NumericType.HitRate] = 1000L,
            [(int)NumericType.DodgeRate] = dodgeRate,
            [(int)NumericType.CritRate] = critRate,
            [(int)NumericType.CritDamage] = critDamage,
            [(int)NumericType.MoveSpeed] = moveSpeed,
            [(int)NumericType.LifestealPct] = lifestealPct,
            [(int)NumericType.ArmorPenPct] = armorPenPct,
            [(int)NumericType.HealIncPct] = healIncPct,
            [(int)NumericType.CdrPct] = cdrPct
        };
    }
}
