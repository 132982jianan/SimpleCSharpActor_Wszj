using Common.Db.Model;
using Common.Di;
using Common.Modules.Config;
using Common.Modules.Event;
using Game.Modules.Event;
using Game.Modules.Player;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Quest.Manager;

/*
 功能：主线、支线、每日环与公会任务事件驱动与领奖管理器，通过订阅玩家领域事件在 PlayerActor 邮箱内实时推进任务进度。
 */
public sealed class QuestManager
{
    [Inject] private MmoConfigModule _mmoConfigModule = null!;
    [Inject] private PlayerService _playerService = null!;
    [Inject] private EventService _eventService = null!;

    /*
     功能：（Game 启动初始化）向 EventService 订阅怪物击杀、副本通关、装备强化及加入公会事件以驱动任务自动推进。
     */
    public void SubscribeEvents()
    {
        _eventService.Subscribe<PlayerMonsterKilledEvent>("Quest.OnMonsterKilled", OnMonsterKilledAsync);
        _eventService.Subscribe<PlayerDungeonClearedEvent>("Quest.OnDungeonCleared", OnDungeonClearedAsync);
        _eventService.Subscribe<PlayerEquipEnhancedEvent>("Quest.OnEquipEnhanced", OnEquipEnhancedAsync);
        _eventService.Subscribe<PlayerGuildJoinedEvent>("Quest.OnGuildJoined", OnGuildJoinedAsync);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验任务配置并接取新任务（已接任务幂等返回），随后推送任务状态给客户端。
     */
    public Task HandleQuestAcceptAsync(PlayerActor playerActor, QuestAcceptReq acceptReq)
    {
        // 1. 校验目标任务配置是否存在
        var state = playerActor.MustState();
        var questCfg = _mmoConfigModule.Tables.TbQuestConfig.GetOrDefault(acceptReq.QuestId);
        if (questCfg is null)
        {
            _playerService.PushToPlayer(state, new QuestAcceptResp { Code = ErrorCode.QuestNotFound });
            return Task.CompletedTask;
        }

        // 2. 若角色尚未持有该任务则创建进行中记录（State == 1）并标记脏数据
        var existing = state.DbRole.Quests.FirstOrDefault(quest => quest.QuestId == acceptReq.QuestId);
        if (existing is null)
        {
            existing = new QuestDoc { QuestId = acceptReq.QuestId, Progress = 0, State = 1 };
            state.DbRole.Quests.Add(existing);
            state.Dirty = true;
        }

        // 3. 推送接取结果与任务实体快照
        _playerService.PushToPlayer(state, new QuestAcceptResp { Code = ErrorCode.ErrOk, Quest = _playerService.BuildQuestProto(existing) });
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）推进匹配指定 NPC 的对话类任务进度，并将发生变更的任务列表回传客户端。
     */
    public Task HandleQuestTalkNpcAsync(PlayerActor playerActor, QuestTalkNpcReq talkReq)
    {
        // 1. 按目标类型 1（NPC 对话）推进角色进行中的匹配任务
        var updated = AdvanceQuests(playerActor, targetType: 1, targetId: talkReq.NpcId, delta: 1);

        // 2. 组装受影响的任务状态列表并推送回包
        var resp = new QuestTalkNpcResp { Code = ErrorCode.ErrOk };
        foreach (var quest in updated)
        {
            resp.Updated.Add(_playerService.BuildQuestProto(quest));
        }
        _playerService.PushToPlayer(playerActor.MustState(), resp);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）校验任务已完成状态，发放金币/经验/道具奖励并自动接取后续任务，同步货币与红点。
     */
    public async Task HandleQuestClaimAsync(PlayerActor playerActor, QuestClaimReq claimReq)
    {
        // 1. 校验任务记录存在性、是否已领奖及是否处于可领取完成态（State == 2）
        var state = playerActor.MustState();
        var role = state.DbRole;
        var questDoc = role.Quests.FirstOrDefault(quest => quest.QuestId == claimReq.QuestId);
        if (questDoc is null)
        {
            _playerService.PushToPlayer(state, new QuestClaimResp { Code = ErrorCode.QuestNotFound });
            return;
        }
        if (questDoc.State == 3)
        {
            _playerService.PushToPlayer(state, new QuestClaimResp { Code = ErrorCode.QuestAlreadyClaimed });
            return;
        }
        if (questDoc.State != 2)
        {
            _playerService.PushToPlayer(state, new QuestClaimResp { Code = ErrorCode.QuestNotCompleted });
            return;
        }

        var questCfg = _mmoConfigModule.Tables.TbQuestConfig.GetOrDefault(claimReq.QuestId);
        if (questCfg is null)
        {
            _playerService.PushToPlayer(state, new QuestClaimResp { Code = ErrorCode.ErrConfigNotFound });
            return;
        }

        // 2. 标记任务已领奖（State == 3）并依次发放金币、经验与道具奖励
        questDoc.State = 3;
        _playerService.AddCurrency(role, CurrencyType.CurrencyGold, questCfg.RewardGold);
        await _playerService.AddExperienceAsync(playerActor, questCfg.RewardExp);
        if (questCfg.RewardItemId > 0)
        {
            await _playerService.AddItemToBagAsync(state, questCfg.RewardItemId, Math.Max(1, questCfg.RewardItemCount), bound: false);
        }

        // 3. 若配置存在后续任务且尚未接取，则自动挂入角色任务列表
        var nextQuestId = 0;
        if (questCfg.NextQuestId > 0 && role.Quests.All(quest => quest.QuestId != questCfg.NextQuestId))
        {
            nextQuestId = questCfg.NextQuestId;
            role.Quests.Add(new QuestDoc { QuestId = nextQuestId, Progress = 0, State = 1 });
        }

        // 4. 标记脏数据，刷新货币与红点并推送领奖回执
        state.Dirty = true;
        _playerService.PushCurrencyUpdate(state);
        _playerService.PushRedPoints(state);

        var resp = new QuestClaimResp
        {
            Code = ErrorCode.ErrOk,
            QuestId = claimReq.QuestId,
            NextQuestId = nextQuestId
        };
        resp.Rewards.Add(new IntPair { Key = -(int)CurrencyType.CurrencyGold, Value = questCfg.RewardGold });
        if (questCfg.RewardItemId > 0)
        {
            resp.Rewards.Add(new IntPair { Key = questCfg.RewardItemId, Value = questCfg.RewardItemCount });
        }
        _playerService.PushToPlayer(state, resp);
    }

    /*
     功能：（Game.PlayerActor 邮箱内，事件回调）监听玩家击杀怪物事件并推进击杀类任务（targetType == 2）。
     */
    private Task OnMonsterKilledAsync(PlayerMonsterKilledEvent killEvent)
    {
        AdvanceQuests(killEvent.PlayerActor, targetType: 2, targetId: killEvent.MonsterId, delta: 1);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内，事件回调）监听玩家副本通关事件并推进副本类任务（targetType == 3）。
     */
    private Task OnDungeonClearedAsync(PlayerDungeonClearedEvent clearEvent)
    {
        AdvanceQuests(clearEvent.PlayerActor, targetType: 3, targetId: clearEvent.DungeonId, delta: 1);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内，事件回调）监听玩家装备强化事件并推进装备强化类任务（targetType == 4）。
     */
    private Task OnEquipEnhancedAsync(PlayerEquipEnhancedEvent enhanceEvent)
    {
        AdvanceQuests(enhanceEvent.PlayerActor, targetType: 4, targetId: 0, delta: 1);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内，事件回调）监听玩家加入公会事件并推进公会类任务（targetType == 5）。
     */
    private Task OnGuildJoinedAsync(PlayerGuildJoinedEvent guildEvent)
    {
        AdvanceQuests(guildEvent.PlayerActor, targetType: 5, targetId: 0, delta: 1);
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）按目标类型与目标 ID 批量推进进行中任务进度，达到目标次数时切为可领奖态并推送更新与红点。
     */
    private List<QuestDoc> AdvanceQuests(PlayerActor playerActor, int targetType, int targetId, int delta)
    {
        // 1. 遍历所有进行中任务，筛选目标类型与目标 ID 匹配的任务并累加进度
        var state = playerActor.MustState();
        var updated = new List<QuestDoc>();
        foreach (var questDoc in state.DbRole.Quests)
        {
            if (questDoc.State != 1)
            {
                continue;
            }
            var questCfg = _mmoConfigModule.Tables.TbQuestConfig.GetOrDefault(questDoc.QuestId);
            if (questCfg is null || questCfg.TargetType != targetType)
            {
                continue;
            }
            if (questCfg.TargetId > 0 && questCfg.TargetId != targetId)
            {
                continue;
            }
            questDoc.Progress = Math.Min(questCfg.TargetCount, questDoc.Progress + delta);
            if (questDoc.Progress >= questCfg.TargetCount)
            {
                questDoc.State = 2;
            }
            updated.Add(questDoc);
        }

        // 2. 若有任务进度变更则标记脏数据、主动推送任务增量更新并刷新红点
        if (updated.Count > 0)
        {
            state.Dirty = true;
            var push = new QuestUpdatePush();
            foreach (var questDoc in updated)
            {
                push.Quests.Add(_playerService.BuildQuestProto(questDoc));
            }
            _playerService.PushToPlayer(state, push);
            _playerService.PushRedPoints(state);
        }
        return updated;
    }
}
