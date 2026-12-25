using Center.Modules.Player.Model;
using Common.Actor;

namespace Center.Modules.Player.Actor;

/// <summary>全服在线玩家路由索引独占状态</summary>
public sealed class CenterPlayerMgrActorState : IActorState
{
    public Dictionary<long, CenterOnlinePlayer> OnlinePlayers { get; } = new();
}
