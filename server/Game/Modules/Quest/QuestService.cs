using Common.Di;
using Common.Service;
using Game.Modules.Player.Actor;
using Game.Modules.Quest.Manager;
using Proto;

namespace Game.Modules.Quest;

/*
 功能：任务体系对外唯一服务入口，负责启动期注册任务事件订阅，并将玩家接取、对话与领奖请求统一委托至 QuestManager。
 */
public sealed class QuestService : IService
{
    [Inject] private QuestManager _questManager = null!;

    /*
     功能：（Game 启动初始化）向事件总线注册击杀怪物、副本通关、装备强化与加入公会任务监听器。
     */
    public Task OnInitAsync()
    {
        _questManager.SubscribeEvents();
        return Task.CompletedTask;
    }

    /*
     功能：（Game.PlayerActor 邮箱内）接取指定任务并下发任务状态。
     */
    public Task HandleQuestAcceptAsync(PlayerActor playerActor, QuestAcceptReq req)
    {
        return _questManager.HandleQuestAcceptAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）提交 NPC 对话并推进对应对话类任务进度。
     */
    public Task HandleQuestTalkNpcAsync(PlayerActor playerActor, QuestTalkNpcReq req)
    {
        return _questManager.HandleQuestTalkNpcAsync(playerActor, req);
    }

    /*
     功能：（Game.PlayerActor 邮箱内）领取已完成任务奖励并自动接取后续任务。
     */
    public Task HandleQuestClaimAsync(PlayerActor playerActor, QuestClaimReq req)
    {
        return _questManager.HandleQuestClaimAsync(playerActor, req);
    }
}
