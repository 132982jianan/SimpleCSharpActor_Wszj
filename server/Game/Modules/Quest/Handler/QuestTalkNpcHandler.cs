using Common.Di;
using Game.ClientMessage;
using Game.Modules.Quest;
using Game.Modules.Player.Actor;
using Proto;

namespace Game.Modules.Quest.Handler;

/// <summary>NPC 对话任务推进处理器</summary>
public sealed class QuestTalkNpcHandler : IPlayerRequestHandler<QuestTalkNpcReq>
{
    [Inject] private QuestService _questService = null!;

    public Task HandleAsync(PlayerActor playerActor, QuestTalkNpcReq questTalkNpcReq)
    {
        return _questService.HandleQuestTalkNpcAsync(playerActor, questTalkNpcReq);
    }
}