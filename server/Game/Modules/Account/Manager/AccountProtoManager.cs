using Common.Db;
using Common.Di;
using Common.Time;
using Game.Modules.Player;
using Proto;

namespace Game.Modules.Account.Manager;

/*
 功能：Account 领域下行 Protobuf 协议组装管理器（Game.AccountActor 邮箱内），统一收口登录、角色列表、创角、删角与随机昵称下行协议组装。
 */
public sealed class AccountProtoManager
{
    [Inject] private PlayerService _playerService = null!;

    /*
     功能：（Game.AccountActor 邮箱内）组装账号登录成功应答 AccountLoginResp，填充区服编号、逻辑时钟及角色摘要列表。
     */
    public AccountLoginResp BuildAccountLoginResp(string accountId, int sectorId, List<DbRole> roles)
    {
        // 1. 初始化基础账号与逻辑时间字段
        var response = new AccountLoginResp
        {
            Code = ErrorCode.ErrOk,
            AccountId = accountId,
            SectorId = sectorId,
            ServerTime = GameClock.Global.NowMillis
        };

        // 2. 逐个转换本区服角色文档为 RoleBrief 摘要
        foreach (var dbRole in roles)
        {
            response.Roles.Add(_playerService.BuildRoleBrief(dbRole));
        }
        return response;
    }

    /*
     功能：（Game.AccountActor 邮箱内）组装当前区服角色列表应答 RoleListResp。
     */
    public RoleListResp BuildRoleListResp(int sectorId, List<DbRole> roles)
    {
        // 1. 初始化区服编号与成功状态码
        var response = new RoleListResp
        {
            Code = ErrorCode.ErrOk,
            SectorId = sectorId
        };

        // 2. 填充角色摘要视图列表
        foreach (var dbRole in roles)
        {
            response.Roles.Add(_playerService.BuildRoleBrief(dbRole));
        }
        return response;
    }

    /*
     功能：（Game.AccountActor 邮箱内）组装创角应答 RoleCreateResp，成功时附带新角色的 RoleBrief 摘要。
     */
    public RoleCreateResp BuildRoleCreateResp(ErrorCode code, DbRole? createdRole = null)
    {
        var response = new RoleCreateResp { Code = code };
        if (createdRole is not null)
        {
            response.Role = _playerService.BuildRoleBrief(createdRole);
        }
        return response;
    }

    /*
     功能：（Game.AccountActor 邮箱内）组装删角应答 RoleDeleteResp。
     */
    public RoleDeleteResp BuildRoleDeleteResp(ErrorCode code, long roleId)
    {
        return new RoleDeleteResp
        {
            Code = code,
            RoleId = roleId
        };
    }

    /*
     功能：（Game.AccountActor 邮箱内）组装随机角色昵称应答 RoleRandomNameResp。
     */
    public RoleRandomNameResp BuildRoleRandomNameResp(string randomName)
    {
        return new RoleRandomNameResp
        {
            Code = ErrorCode.ErrOk,
            Name = randomName
        };
    }
}
