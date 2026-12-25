using Center.Modules.Cache.CenterPlayerInfo.Model;
using Common.Db.Model;
using Proto;

namespace Center.Modules.Guild.Manager;

/*
 功能：Center 公会下行 Protobuf 协议组装管理器，供 GuildManager 调用。
 */
public sealed class GuildProtoManager
{
    /*
     功能：（Center.GuildMgrActor 邮箱内）结合 CenterPlayerSummary 摘要（含在线态）组装下行 GuildMemberEntry。
     */
    public GuildMemberEntry BuildGuildMemberEntry(GuildMemberDoc memberDoc, CenterPlayerSummary? playerInfo)
    {
        return new GuildMemberEntry
        {
            RoleId = memberDoc.RoleId,
            Name = playerInfo?.Name ?? $"角色{memberDoc.RoleId}",
            Profession = playerInfo?.Profession ?? 1,
            Level = playerInfo?.Level ?? 1,
            CombatPower = playerInfo?.CombatPower ?? 0L,
            Position = memberDoc.Position,
            TotalDonate = memberDoc.TotalDonate,
            Online = playerInfo?.Online ?? false
        };
    }
}
