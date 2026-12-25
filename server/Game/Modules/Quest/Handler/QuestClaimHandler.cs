using Common.Di;
using Game.ClientMessage;
using Game.Modules.Quest;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Quest.Handler;

/// <summary>领取任务奖励处理器</summary>
public sealed class QuestClaimHandler : IPlayerRequestHandler<QuestClaimReq>
{
    [Inject] private QuestService _questService = null!;

    public Task HandleAsync(PlayerActor playerActor, QuestClaimReq questClaimReq)
    {
        return _questService.HandleQuestClaimAsync(playerActor, questClaimReq);
    }
}