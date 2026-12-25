using Common.Actor;

namespace Game.Modules.Player.Actor;

/*
 功能：玩家角色主档逻辑 Actor，明确绑定 PlayerActorId 与 PlayerActorState，串行处理角色资产、商城、排行榜、房聊与五子棋业务。
 */
public sealed class PlayerActor : Actor<PlayerActorId, PlayerActorState>
{
    public PlayerActor(PlayerActorId playerActorId, PlayerActorState? initialState) : base(playerActorId, initialState)
    {
    }
}
