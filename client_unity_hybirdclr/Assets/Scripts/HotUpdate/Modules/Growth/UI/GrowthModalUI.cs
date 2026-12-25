using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleRustActor.HotUpdate.Modules.Growth
{
    /*
     功能：独立「角色养成」系统窗口（技能天赋 / 宠物坐骑 / 翅膀神器 / 时装称号 / 成就）。
     */
    public sealed class GrowthModalUI : BaseUI
    {
        private Text _titleText;
        private Text _subtitleText;
        private Transform _tabBar;
        private Transform _actionBar;
        private Transform _listContent;
        private int _activeTab;

        public override void OnInit()
        {
            _titleText = GetText(UIRefKeyConst.TitleText);
            _subtitleText = GetText(UIRefKeyConst.SubtitleText);
            _tabBar = GetTransform(UIRefKeyConst.TabBar);
            _actionBar = GetTransform(UIRefKeyConst.ActionBar);
            _listContent = GetTransform(UIRefKeyConst.ListContent);

            AddClickListener(GetButton(UIRefKeyConst.CloseButton), () => UIManager.HideWindow(UIWindowConst.GrowthModalUI));
            AddEventListener(EventConst.PlayerUpdatedEvent, RefreshView);
        }

        public override void OnShow(object args = null)
        {
            if (_titleText != null) _titleText.text = "角色养成体系";
            RefreshView();
        }

        private void RefreshView()
        {
            RoleDetail role = PlayerModel.Role;
            if (role == null) return;

            if (_subtitleText != null)
            {
                _subtitleText.text = $"战力 {role.CombatPower} | 剩余天赋点 {role.TalentPoints} | 坐骑 {role.MountLevel} 阶 | 翅膀 {role.WingLevel} 阶 | 神器 Lv.{role.ArtifactLevel}";
            }

            MmoModalHelper.ClearContainer(_tabBar);
            MmoModalHelper.AddTabButton(_tabBar, "技能天赋", _activeTab == 0, () => { _activeTab = 0; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "宠物坐骑", _activeTab == 1, () => { _activeTab = 1; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "翅膀神器", _activeTab == 2, () => { _activeTab = 2; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "时装称号", _activeTab == 3, () => { _activeTab = 3; RefreshView(); });
            MmoModalHelper.AddTabButton(_tabBar, "生涯成就", _activeTab == 4, () => { _activeTab = 4; RefreshView(); });

            MmoModalHelper.ClearContainer(_actionBar);
            if (_activeTab == 0)
            {
                MmoModalHelper.AddActionButton(_actionBar, "重置天赋洗点", MmoModalHelper.ColBtnDanger, () => NetClient.Send(new TalentResetReq()), 140f);
            }

            MmoModalHelper.ClearContainer(_listContent);
            switch (_activeTab)
            {
                case 0: RenderSkillsAndTalents(role); break;
                case 1: RenderPetsAndMounts(role); break;
                case 2: RenderWingsAndArtifacts(role); break;
                case 3: RenderFashionsAndTitles(role); break;
                case 4: RenderAchievements(role); break;
            }
        }

        private void RenderSkillsAndTalents(RoleDetail role)
        {
            for (int index = 0; index < role.Skills.Count; index++)
            {
                SkillSlotEntry skill = role.Skills[index];
                cfg.SkillConfig cfg = ConfigManager.GetSkill(skill.SkillId);
                int capturedId = skill.SkillId;
                bool isPassiveOrAura = cfg != null && (cfg.Category == 3 || cfg.Category == 4);
                if (isPassiveOrAura)
                {
                    bool nextEnabled = !skill.PassiveEnabled;
                    string stateText = skill.PassiveEnabled ? "已开启" : "已关闭";
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[被动] {(cfg != null ? cfg.Name : $"技能#{skill.SkillId}")} Lv.{skill.Level}（{stateText}）",
                        cfg != null ? cfg.Desc : string.Empty,
                        "升级技能",
                        MmoModalHelper.ColBtnPrimary,
                        () => NetClient.Send(new SkillUpgradeReq { SkillId = capturedId }),
                        skill.PassiveEnabled ? "关闭被动" : "开启被动",
                        skill.PassiveEnabled ? MmoModalHelper.ColBtnDanger : MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new SkillTogglePassiveReq { SkillId = capturedId, Enabled = nextEnabled }));
                }
                else
                {
                    string slotText = skill.ShortcutSlot > 0 ? $"快捷栏 #{skill.ShortcutSlot}" : "未装配";
                    int nextSlot = skill.ShortcutSlot >= 4 ? 0 : (skill.ShortcutSlot + 1);
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[技能] {(cfg != null ? cfg.Name : $"技能#{skill.SkillId}")} Lv.{skill.Level}（{slotText}）",
                        cfg != null ? cfg.Desc : string.Empty,
                        "升级技能",
                        MmoModalHelper.ColBtnPrimary,
                        () => NetClient.Send(new SkillUpgradeReq { SkillId = capturedId }),
                        nextSlot > 0 ? $"装至槽{nextSlot}" : "卸下槽位",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new SkillEquipSlotReq { SkillId = capturedId, ShortcutSlot = nextSlot }));
                }
            }

            if (ConfigManager.Tables != null)
            {
                foreach (cfg.TalentConfig talent in ConfigManager.Tables.TbTalentConfig.DataList)
                {
                    if (talent.Profession != role.Profession) continue;
                    IntPair current = role.Talents.Find(item => item.Key == talent.Id);
                    long rank = current != null ? current.Value : 0L;
                    int capturedTalentId = talent.Id;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[天赋] {talent.Name} ({rank}/{talent.MaxRank})",
                        $"每级提升 {talent.AttrKey} +{talent.ValuePerRank}",
                        "加点",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new TalentAllocateReq { TalentId = capturedTalentId }));
                }
            }
        }

        private void RenderPetsAndMounts(RoleDetail role)
        {
            MmoModalHelper.AddActionRow(
                _listContent,
                $"[坐骑] 当前 {role.MountLevel} 阶 ({(role.Mounted ? "骑乘中" : "未骑乘")})",
                "消耗坐骑进阶丹提升移速与大量战力属性",
                role.Mounted ? "下马" : "上马",
                MmoModalHelper.ColBtnPrimary,
                () => NetClient.Send(new MountActionReq { ActionType = role.Mounted ? 2 : 1, MountId = role.MountId > 0 ? role.MountId : 201 }),
                "坐骑进阶",
                MmoModalHelper.ColBtnGold,
                () => NetClient.Send(new MountActionReq { ActionType = 3, MountId = 201 }));

            if (ConfigManager.Tables != null)
            {
                foreach (cfg.GrowthConfig item in ConfigManager.Tables.TbGrowthConfig.DataList)
                {
                    if (item.Kind != "PET") continue;
                    PetData pet = role.Pets.Find(p => p.PetId == item.Id);
                    int capturedPetId = item.Id;
                    if (pet == null)
                    {
                        MmoModalHelper.AddActionRow(
                            _listContent,
                            $"[宠物] {item.Name}（未激活）",
                            $"生命+{item.HpBonus} 攻击+{item.AtkBonus} 战力+{item.PowerScore}",
                            "激活宠物",
                            MmoModalHelper.ColBtnSuccess,
                            () => NetClient.Send(new PetActionReq { ActionType = 1, PetId = capturedPetId }));
                    }
                    else
                    {
                        MmoModalHelper.AddActionRow(
                            _listContent,
                            $"[宠物] {item.Name} Lv.{pet.Level} {(pet.Deployed ? "【出战中】" : "【休息】")}",
                            $"消耗灵兽成长口粮升级培养",
                            pet.Deployed ? "休息" : "出战",
                            MmoModalHelper.ColBtnPrimary,
                            () => NetClient.Send(new PetActionReq { ActionType = pet.Deployed ? 3 : 2, PetId = capturedPetId }),
                            "升级",
                            MmoModalHelper.ColBtnGold,
                            () => NetClient.Send(new PetActionReq { ActionType = 4, PetId = capturedPetId }));
                    }
                }
            }
        }

        private void RenderWingsAndArtifacts(RoleDetail role)
        {
            MmoModalHelper.AddActionRow(
                _listContent,
                $"[翅膀] 光辉圣翼 · 当前 {role.WingLevel} 阶",
                "消耗圣光翅膀之羽进阶，大幅提升全属性与外观",
                "翅膀进阶",
                MmoModalHelper.ColBtnGold,
                () => NetClient.Send(new WingUpgradeReq()));

            if (ConfigManager.Tables != null)
            {
                foreach (cfg.GrowthConfig item in ConfigManager.Tables.TbGrowthConfig.DataList)
                {
                    if (item.Kind != "ARTIFACT") continue;
                    int capturedId = item.Id;
                    bool equipped = role.ArtifactId == item.Id;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[神器] {item.Name} {(equipped ? $"（已佩戴 Lv.{role.ArtifactLevel}）" : string.Empty)}",
                        $"生命+{item.HpBonus} 攻击+{item.AtkBonus} 战力+{item.PowerScore}",
                        "觉醒/升阶",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new ArtifactActionReq { ActionType = 1, ArtifactId = capturedId }),
                        "佩戴",
                        MmoModalHelper.ColBtnPrimary,
                        () => NetClient.Send(new ArtifactActionReq { ActionType = 2, ArtifactId = capturedId }));
                }
            }
        }

        private void RenderFashionsAndTitles(RoleDetail role)
        {
            if (ConfigManager.Tables == null) return;
            foreach (cfg.GrowthConfig item in ConfigManager.Tables.TbGrowthConfig.DataList)
            {
                int capturedId = item.Id;
                if (item.Kind == "FASHION")
                {
                    bool unlocked = role.UnlockedFashions.Contains(item.Id);
                    bool wearing = role.FashionId == item.Id;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[时装] {item.Name} {(wearing ? "【穿戴中】" : (unlocked ? "【已拥有】" : $"【{item.CostBase} 钻石】"))}",
                        $"生命+{item.HpBonus} 攻击+{item.AtkBonus} 战力+{item.PowerScore}",
                        wearing ? "卸下" : (unlocked ? "穿戴" : "解锁穿戴"),
                        MmoModalHelper.ColBtnPrimary,
                        () => NetClient.Send(new FashionEquipReq { FashionId = wearing ? 0 : capturedId, Unlock = !unlocked }));
                }
                else if (item.Kind == "TITLE")
                {
                    bool wearing = role.TitleId == item.Id;
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[称号] {item.Name} {(wearing ? "【佩戴中】" : string.Empty)}",
                        $"生命+{item.HpBonus} 攻击+{item.AtkBonus}",
                        wearing ? "隐藏" : "佩戴称号",
                        MmoModalHelper.ColBtnGold,
                        () => NetClient.Send(new TitleEquipReq { TitleId = wearing ? 0 : capturedId }));
                }
            }
        }

        private void RenderAchievements(RoleDetail role)
        {
            if (ConfigManager.Tables == null) return;
            foreach (cfg.GrowthConfig item in ConfigManager.Tables.TbGrowthConfig.DataList)
            {
                if (item.Kind != "ACHIEVEMENT") continue;
                IntPair statePair = role.Achievements.Find(a => a.Key == item.Id);
                long status = statePair != null ? statePair.Value : 0L;
                string statusText = status == 2 ? "已领取" : (status == 1 ? "可领取奖励" : "进行中");
                int capturedId = item.Id;

                if (status == 1)
                {
                    MmoModalHelper.AddActionRow(
                        _listContent,
                        $"[成就] {item.Name}（{statusText}）",
                        $"奖励战力加成 +{item.PowerScore} 与大量货币",
                        "领取奖励",
                        MmoModalHelper.ColBtnSuccess,
                        () => NetClient.Send(new AchievementClaimReq { AchievementId = capturedId }));
                }
                else
                {
                    MmoModalHelper.AddInfoRow(_listContent, $"[成就] {item.Name}（{statusText}）", $"战力加成 +{item.PowerScore}");
                }
            }
        }
    }
}
