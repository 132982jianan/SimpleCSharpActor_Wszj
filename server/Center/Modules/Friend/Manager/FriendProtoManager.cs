using Center.Modules.Player.Model;
using Common.Db;
using Common.Db.Model;
using Proto;

namespace Center.Modules.Friend.Manager;

/*
 功能：Center 好友领域文档到 Protobuf 下行协议的统一组装管理器。
 */
public sealed class FriendProtoManager
{
    /*
     功能：（Center.FriendManager -> FriendProtoManager）结合实时在线快照将好友关系子文档组装为下行 FriendEntry。
     */
    public FriendEntry BuildFriendEntry(FriendRelationDoc relationDoc, CenterOnlinePlayer? onlineSnapshot)
    {
        return new FriendEntry
        {
            RoleId = relationDoc.RoleId,
            SectorId = relationDoc.SectorId,
            Name = onlineSnapshot?.Name ?? relationDoc.Name,
            Profession = onlineSnapshot?.Profession ?? relationDoc.Profession,
            Level = onlineSnapshot?.Level ?? relationDoc.Level,
            CombatPower = onlineSnapshot?.CombatPower ?? relationDoc.CombatPower,
            Intimacy = relationDoc.Intimacy,
            Online = onlineSnapshot is not null
        };
    }

    /*
     功能：（Center.FriendManager -> FriendProtoManager）从角色持久化文档提取好友关系基础快照。
     */
    public FriendRelationDoc BuildRelationFromRole(DbRole dbRole)
    {
        return new FriendRelationDoc
        {
            RoleId = dbRole.RoleId,
            SectorId = dbRole.SectorId,
            Name = dbRole.Name,
            Profession = dbRole.Profession,
            Level = dbRole.Level,
            CombatPower = dbRole.CombatPower
        };
    }

    /*
     功能：（Center.FriendManager -> FriendProtoManager）从在线路由快照提取好友关系基础快照。
     */
    public FriendRelationDoc BuildRelationFromOnlinePlayer(CenterOnlinePlayer onlinePlayer)
    {
        return new FriendRelationDoc
        {
            RoleId = onlinePlayer.RoleId,
            SectorId = onlinePlayer.SectorId,
            Name = onlinePlayer.Name,
            Profession = onlinePlayer.Profession,
            Level = onlinePlayer.Level,
            CombatPower = onlinePlayer.CombatPower
        };
    }

    /*
     功能：（Center.FriendManager -> FriendProtoManager）拷贝一份独立的好友关系子文档用于写入目标列表。
     */
    public FriendRelationDoc CloneRelation(FriendRelationDoc sourceRelation)
    {
        return new FriendRelationDoc
        {
            RoleId = sourceRelation.RoleId,
            SectorId = sourceRelation.SectorId,
            Name = sourceRelation.Name,
            Profession = sourceRelation.Profession,
            Level = sourceRelation.Level,
            CombatPower = sourceRelation.CombatPower,
            Intimacy = sourceRelation.Intimacy
        };
    }
}
