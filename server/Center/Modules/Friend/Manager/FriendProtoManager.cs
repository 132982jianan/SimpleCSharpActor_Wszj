using Center.Modules.Cache.CenterPlayerInfo.Model;
using Proto;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 好友领域 Protobuf 下行协议组装管理器（直接基于 CenterPlayerInfoService 统一玩家摘要组装 FriendEntry）。
 */
public sealed class FriendProtoManager
{
    /*
     功能：（Center.FriendManager -> FriendProtoManager）结合 CenterPlayerSummary 摘要（含在线态）组装下行 FriendEntry。
     */
    public FriendEntry BuildFriendEntry(long roleId, int intimacy, CenterPlayerSummary? playerInfo)
    {
        return new FriendEntry
        {
            RoleId = roleId,
            SectorId = playerInfo?.SectorId ?? 1,
            Name = playerInfo?.Name ?? $"角色{roleId}",
            Profession = playerInfo?.Profession ?? 1,
            Level = playerInfo?.Level ?? 1,
            CombatPower = playerInfo?.CombatPower ?? 0L,
            Intimacy = intimacy,
            Online = playerInfo?.Online ?? false
        };
    }
}
