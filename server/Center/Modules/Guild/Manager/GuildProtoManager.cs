using Common.Db.Model;
using Proto;

namespace Center.Modules.Guild.Manager;

/*
功能：Center 公会下行 Protobuf 协议组装管理器，供 GuildManager 调用。
*/
public sealed class GuildProtoManager
{
    /*
    功能：（Center.GuildMgrActor 邮箱内）将公会成员持久化子文档与在线态组装为下行 GuildMemberEntry。
    */
    public GuildMemberEntry BuildGuildMemberEntry(GuildMemberDoc memberDoc, bool isOnline)
    {
        return new GuildMemberEntry
        {
            RoleId = memberDoc.RoleId,
            Name = memberDoc.Name,
            Profession = memberDoc.Profession,
            Level = memberDoc.Level,
            CombatPower = memberDoc.CombatPower,
            Position = memberDoc.Position,
            TotalDonate = memberDoc.TotalDonate,
            Online = isOnline
        };
    }
}
