using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Game.Modules.Map;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;
using Rpc;

namespace Game.Modules.Gm.Manager;

/*
 功能：分类 GM 调试指令管理器，支持战斗、养成、玩法三大类中文与英文别名调试命令并在 PlayerActor 邮箱内调度本地或地图/跨服操作。
 */
public sealed class GmManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private MapService _mapService = null!;

    private static readonly GmCommandDesc[] CommandCatalog =
    [
        new() { Category = "战斗", Command = "切职业", Usage = "切职业 1~4", Desc = "立即切换角色职业并学会全部本职业技能(1战士 2法师 3刺客 4弓手)" },
        new() { Category = "战斗", Command = "刷怪", Usage = "刷怪 1001", Desc = "在角色身旁刷出指定怪物或木桩" },
        new() { Category = "战斗", Command = "加Buff", Usage = "加Buff 1003", Desc = "给自身施加指定 BuffConfig ID" },
        new() { Category = "战斗", Command = "属性面板", Usage = "属性面板", Desc = "查看当前地图实体 5 层实时战斗属性与护盾/Buff数" },
        new() { Category = "养成", Command = "加物品", Usage = "加物品 3003 1", Desc = "向背包发放指定道具或装备" },
        new() { Category = "养成", Command = "加货币", Usage = "加货币 3 5000", Desc = "发放指定货币(1金币 2绑钻 3钻石 4荣誉 5公会贡献)" },
        new() { Category = "养成", Command = "加经验", Usage = "加经验 5000", Desc = "直接增加角色经验并触发升级与天赋点" },
        new() { Category = "玩法", Command = "跨服传送", Usage = "跨服传送 201", Desc = "一键触发单库极简直连切服进入跨服龙脊荒原" }
    ];

    /*
     功能：（Game.PlayerActor 邮箱内）组装并下发服务端预置的分类 GM 调试指令目录。
     */
    public Task HandleGmListAsync(PlayerActor playerActor, GmListReq listReq)
    {
        // 1. 组装预置 GM 指令列表并推送给客户端
        var response = new GmListResp { Code = ErrorCode.ErrOk };
        response.Commands.AddRange(CommandCatalog);
        _playerService.PushToPlayer(playerActor.MustState(), response);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内 / 可选 -> Game.MapActor / Center.CrossMapRouteActor）解析命令行参数并分发执行切职业、发物品/货币/经验、地图刷怪/加 Buff/查属性或跨服传送指令。
     */
    public async Task HandleGmCommandAsync(PlayerActor playerActor, GmCommandReq cmdReq)
    {
        // 1. 拆分并校验 GM 命令行输入，空指令直接返回参数错误
        var state = playerActor.MustState();
        var role = state.DbRole;
        var parts = (cmdReq.CommandLine ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            _playerService.PushToPlayer(state, new GmCommandResp { Code = ErrorCode.ErrInvalidParam, Output = "指令不能为空" });
            return;
        }

        // 2. 按小写指令名路由到对应的本地角色操作、MapActor 调试调用或跨服传送编排
        var command = parts[0].ToLowerInvariant();
        string output;
        switch (command)
        {
            case "切职业":
            case "job":
                if (parts.Length < 2 || !int.TryParse(parts[1], out var targetProf) || _mmoConfigModule.Tables.TbProfessionConfig.GetOrDefault(targetProf) is not { } profCfg)
                {
                    output = "用法: 切职业 1~4";
                    break;
                }
                role.Profession = profCfg.Id;
                role.Skills.Clear();
                var slot = 1;
                foreach (var skillId in profCfg.InitSkillIds)
                {
                    role.Skills.Add(new SkillSlotDoc { SkillId = skillId, Level = 1, ShortcutSlot = slot <= 6 ? slot++ : 0, PassiveEnabled = true });
                }
                await _playerService.RecalculateAndSyncAttrsAsync(playerActor);
                output = $"已切换为 {profCfg.Name} 并学会全部技能";
                break;

            case "加物品":
            case "additem":
                if (parts.Length < 2 || !int.TryParse(parts[1], out var itemId))
                {
                    output = "用法: 加物品 <itemId> [count]";
                    break;
                }
                var count = parts.Length >= 3 && int.TryParse(parts[2], out var parsedCount) ? parsedCount : 1;
                await _playerService.AddItemToBagAsync(state, itemId, Math.Max(1, count), bound: false);
                output = $"已发放道具 #{itemId} x{count}";
                break;

            case "加货币":
            case "addcurrency":
                if (parts.Length < 3 || !int.TryParse(parts[1], out var currencyId) || !long.TryParse(parts[2], out var amount))
                {
                    output = "用法: 加货币 <1~6> <amount>";
                    break;
                }
                _playerService.AddCurrency(role, (CurrencyType)currencyId, amount);
                _playerService.PushCurrencyUpdate(state);
                state.Dirty = true;
                output = $"已发放货币 #{currencyId} +{amount}";
                break;

            case "加经验":
            case "addexp":
                if (parts.Length < 2 || !long.TryParse(parts[1], out var expAmount))
                {
                    output = "用法: 加经验 <exp>";
                    break;
                }
                await _playerService.AddExperienceAsync(playerActor, expAmount);
                output = $"已增加经验 {expAmount}，当前等级 Lv.{role.Level}";
                break;

            case "刷怪":
            case "spawn":
                var monsterId = parts.Length >= 2 && int.TryParse(parts[1], out var parsedMobId) ? parsedMobId : 1001;
                if (state.CurrentMapInstanceId > 0L)
                {
                    var spawnAnswer = await _mapService.CallGmSpawnMonsterAsync(state.CurrentMapInstanceId, role.RoleId, monsterId);
                    output = spawnAnswer?.Message ?? "已刷怪";
                }
                else
                {
                    output = "当前未进入地图";
                }
                break;

            case "加buff":
            case "addbuff":
                var buffId = parts.Length >= 2 && int.TryParse(parts[1], out var parsedBuffId) ? parsedBuffId : 1003;
                if (state.CurrentMapInstanceId > 0L)
                {
                    var buffAnswer = await _mapService.CallGmAddBuffAsync(state.CurrentMapInstanceId, role.RoleId, buffId);
                    output = buffAnswer?.Message ?? $"已施加 Buff #{buffId}";
                }
                else
                {
                    output = "当前未进入地图";
                }
                break;

            case "属性面板":
            case "stats":
                if (state.CurrentMapInstanceId > 0L)
                {
                    var statAnswer = await _mapService.CallInspectStatsAsync(state.CurrentMapInstanceId, role.RoleId);
                    output = statAnswer?.Message ?? "无数据";
                }
                else
                {
                    output = $"CombatPower={role.CombatPower}, Level={role.Level}";
                }
                break;

            case "跨服传送":
            case "cross":
                var targetMapId = parts.Length >= 2 && int.TryParse(parts[1], out var parsedMapId) ? parsedMapId : 201;
                await _mapService.HandleMapChangeMapReqAsync(playerActor, new MapChangeMapReq { TargetMapId = targetMapId });
                output = $"已发起传送至地图 #{targetMapId}";
                break;

            default:
                output = $"未知 GM 指令: {parts[0]}";
                break;
        }

        // 3. 将指令执行输出文本推送回客户端
        _playerService.PushToPlayer(state, new GmCommandResp
        {
            Code = ErrorCode.ErrOk,
            Output = output
        });
    }
}
