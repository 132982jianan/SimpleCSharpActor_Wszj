using Common.Db;
using Common.Db.Model;
using Proto;

namespace Game.Modules.Player.Manager;

/*
 功能：Player 领域下行 Protobuf 协议组装管理器（Game.PlayerActor / Game.AccountActor 邮箱内），统一组装角色摘要、全量主档详情与道具/装备/技能/宠物/任务视图。
 */
public sealed class PlayerProtoManager
{
    /*
     功能：（Game.PlayerActor / Game.AccountActor 邮箱内）将角色文档转换为选角或查看场景玩家使用的 RoleBrief 摘要结构。
     */
    public RoleBrief BuildRoleBrief(DbRole dbRole)
    {
        return new RoleBrief
        {
            RoleId = dbRole.RoleId,
            SectorId = dbRole.SectorId,
            Name = dbRole.Name,
            Profession = dbRole.Profession,
            Level = dbRole.Level,
            CombatPower = dbRole.CombatPower,
            MapId = dbRole.MapId,
            FashionId = dbRole.FashionId,
            WingLevel = dbRole.WingLevel,
            LastLoginAt = dbRole.LastLoginAt
        };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将单个背包或装备道具文档转换为 ItemData 下行协议结构。
     */
    public ItemData BuildItemProto(ItemDoc itemDoc)
    {
        return new ItemData
        {
            Uid = itemDoc.Uid,
            ItemId = itemDoc.ItemId,
            Count = itemDoc.Count,
            Bound = itemDoc.Bound,
            BagSlot = itemDoc.BagSlot,
            Quality = itemDoc.Quality,
            Score = itemDoc.Score,
            RefineLevel = itemDoc.RefineLevel
        };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将装备部位槽位文档（含强化等级、已穿装备与宝石孔位）转换为 EquipSlotData 协议结构。
     */
    public EquipSlotData BuildEquipSlotProto(EquipSlotDoc equipSlotDoc)
    {
        // 1. 填充部位编号与部位强化等级
        var equipSlotData = new EquipSlotData
        {
            Slot = equipSlotDoc.Slot,
            EnhanceLevel = equipSlotDoc.EnhanceLevel
        };

        // 2. 如有穿戴装备则转换装备详情，并追加全部镶嵌宝石编号
        if (equipSlotDoc.Equip is not null)
        {
            equipSlotData.Equip = BuildItemProto(equipSlotDoc.Equip);
        }
        equipSlotData.GemIds.AddRange(equipSlotDoc.GemIds);
        return equipSlotData;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将角色技能槽文档转换为 SkillSlotEntry 协议结构。
     */
    public SkillSlotEntry BuildSkillSlotProto(SkillSlotDoc skillSlotDoc)
    {
        return new SkillSlotEntry
        {
            SkillId = skillSlotDoc.SkillId,
            Level = skillSlotDoc.Level,
            ShortcutSlot = skillSlotDoc.ShortcutSlot,
            PassiveEnabled = skillSlotDoc.PassiveEnabled
        };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将宠物养成文档转换为 PetData 协议结构。
     */
    public PetData BuildPetProto(PetDoc petDoc)
    {
        return new PetData
        {
            PetId = petDoc.PetId,
            Level = petDoc.Level,
            Star = petDoc.Star,
            Deployed = petDoc.Deployed
        };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将任务进度文档转换为 QuestEntry 协议结构。
     */
    public QuestEntry BuildQuestProto(QuestDoc questDoc)
    {
        return new QuestEntry
        {
            QuestId = questDoc.QuestId,
            Progress = questDoc.Progress,
            State = questDoc.State
        };
    }

    /*
     功能：（Game.PlayerActor 邮箱内）将 DbRole 主档与当前队伍、分线、基础属性快照及当日逻辑日标识组装为登录下发全量视图 RoleDetail。
     */
    public RoleDetail BuildRoleDetail(DbRole dbRole, long teamId, int lineId, Dictionary<int, long>? attrsSnapshot, string todayKey)
    {
        // 1. 组装角色基础信息、位置朝向、外观养成、社交归属与活跃度标量字段
        var roleDetail = new RoleDetail
        {
            RoleId = dbRole.RoleId,
            SectorId = dbRole.SectorId,
            Name = dbRole.Name,
            Profession = dbRole.Profession,
            Level = dbRole.Level,
            Exp = dbRole.Exp,
            CombatPower = dbRole.CombatPower,
            MapId = dbRole.MapId,
            LineId = lineId,
            Pos = new Vector3Proto { X = dbRole.PosX, Y = dbRole.PosY, Z = dbRole.PosZ },
            Yaw = dbRole.Yaw,
            Hp = dbRole.Hp,
            MaxHp = dbRole.MaxHp,
            Mp = dbRole.Mp,
            MaxMp = dbRole.MaxMp,
            PkMode = dbRole.PkMode,
            EvilValue = dbRole.EvilValue,
            GuildId = dbRole.GuildId,
            GuildName = dbRole.GuildName,
            TeamId = teamId,
            MountId = dbRole.MountId,
            MountLevel = dbRole.MountLevel,
            Mounted = dbRole.Mounted,
            WingLevel = dbRole.WingLevel,
            ArtifactId = dbRole.ArtifactId,
            ArtifactLevel = dbRole.ArtifactId > 0 && dbRole.ArtifactLevels.TryGetValue(dbRole.ArtifactId.ToString(), out var artLevel) ? artLevel : 0,
            FashionId = dbRole.FashionId,
            TitleId = dbRole.TitleId,
            TowerMaxFloor = dbRole.TowerMaxFloor,
            ArenaScore = dbRole.ArenaScore,
            TalentPoints = dbRole.TalentPoints,
            SignInDays = dbRole.SignInDays,
            TodaySigned = string.Equals(dbRole.LastSignInDay, todayKey, StringComparison.Ordinal),
            DailyActivity = dbRole.DailyActivity,
            BattlePassLevel = dbRole.BattlePassLevel
        };

        // 2. 填充多货币余额、背包道具与装备部位槽位集合
        foreach (var currencyPair in dbRole.Currencies)
        {
            if (int.TryParse(currencyPair.Key, out var currencyTypeId))
            {
                roleDetail.Currencies.Add(new CurrencyEntry { CurrencyType = currencyTypeId, Amount = currencyPair.Value });
            }
        }
        foreach (var itemDoc in dbRole.BagItems)
        {
            roleDetail.BagItems.Add(BuildItemProto(itemDoc));
        }
        foreach (var equipSlotDoc in dbRole.EquipSlots)
        {
            roleDetail.EquipSlots.Add(BuildEquipSlotProto(equipSlotDoc));
        }

        // 3. 填充技能、天赋、宠物、时装/称号图鉴、成就与任务列表
        foreach (var skillSlotDoc in dbRole.Skills)
        {
            roleDetail.Skills.Add(BuildSkillSlotProto(skillSlotDoc));
        }
        foreach (var talentPair in dbRole.Talents)
        {
            if (int.TryParse(talentPair.Key, out var talentId))
            {
                roleDetail.Talents.Add(new IntPair { Key = talentId, Value = talentPair.Value });
            }
        }
        foreach (var petDoc in dbRole.Pets)
        {
            roleDetail.Pets.Add(BuildPetProto(petDoc));
        }
        roleDetail.UnlockedFashions.AddRange(dbRole.UnlockedFashions);
        roleDetail.UnlockedTitles.AddRange(dbRole.UnlockedTitles);
        foreach (var achievementPair in dbRole.Achievements)
        {
            if (int.TryParse(achievementPair.Key, out var achievementId))
            {
                roleDetail.Achievements.Add(new IntPair { Key = achievementId, Value = achievementPair.Value });
            }
        }
        foreach (var questDoc in dbRole.Quests)
        {
            roleDetail.Quests.Add(BuildQuestProto(questDoc));
        }

        // 4. 填充全量重算后的基础战斗属性快照与已领取活跃度档位
        if (attrsSnapshot is not null)
        {
            foreach (var attrPair in attrsSnapshot)
            {
                roleDetail.Attrs.Add(new IntPair { Key = attrPair.Key, Value = attrPair.Value });
            }
        }
        roleDetail.ClaimedActivities.AddRange(dbRole.ClaimedActivities);
        return roleDetail;
    }
}
