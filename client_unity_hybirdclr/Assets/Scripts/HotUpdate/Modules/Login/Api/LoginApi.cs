using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Login
{
    /*
     功能：MMO 登录、多角色创删与跨服直连免选角令牌登录协议封装。
     */
    public static class LoginApi
    {
        public static bool AccountLogin(string loginName, string token = "")
        {
            return NetClient.Send(new AccountLoginReq
            {
                LoginType = LoginType.LoginDebug,
                LoginName = loginName ?? string.Empty,
                Token = token ?? string.Empty,
            });
        }

        public static bool RoleList()
        {
            return NetClient.Send(new RoleListReq());
        }

        public static bool RoleCreate(string roleName, int profession)
        {
            return NetClient.Send(new RoleCreateReq
            {
                Name = roleName ?? string.Empty,
                Profession = profession,
            });
        }

        public static bool RoleDelete(long roleId)
        {
            return NetClient.Send(new RoleDeleteReq { RoleId = roleId });
        }

        public static bool RoleRandomName(int profession = 1)
        {
            return NetClient.Send(new RoleRandomNameReq { Profession = profession });
        }

        public static bool PlayerLogin(long roleId)
        {
            return NetClient.Send(new PlayerLoginReq { RoleId = roleId });
        }

        public static bool TransferLogin(string transferToken, long roleId)
        {
            return NetClient.Send(new TransferLoginReq
            {
                TransferToken = transferToken ?? string.Empty,
                RoleId = roleId,
            });
        }

        public static bool ReturnToSelectRole()
        {
            return NetClient.Send(new ReturnToSelectRoleReq());
        }
    }
}
