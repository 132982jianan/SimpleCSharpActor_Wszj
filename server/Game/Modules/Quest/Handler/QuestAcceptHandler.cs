using Common.Di;
using Game.ClientMessage;
using Game.Modules.Quest;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Quest.Handler;

/// <summary>接取任务处理器</summary>
public sealed class QuestAcceptHandler : IPlayerRequestHandler<QuestAcceptReq>
{
    [Inject] private QuestService _questService = null!;

    public Task HandleAsync(PlayerActor playerActor, QuestAcceptReq questAcceptReq)
    {
        return _questService.HandleQuestAcceptAsync(playerActor, questAcceptReq);
    }
}