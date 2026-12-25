using System.Collections.Generic;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Login
{
    public sealed class SectorServerInfo
    {
        public int SectorId;
        public string Name;
        public string WsUrl;
    }

    /*
     功能：MMO 登录、多区服寻址与 4 职业多角色列表数据模型。
     */
    public static class LoginModel
    {
        public static ScreenConst Screen { get; set; } = ScreenConst.Login;
        public static bool Loading { get; set; }
        public static string LoginName { get; private set; } = string.Empty;
        public static string PortalUrl { get; private set; } = NetConst.DefaultPortalUrl;
        public static int SelectedSectorId { get; set; } = GameConst.FallbackSectorId;
        public static string AccountId { get; set; } = string.Empty;
        public static string LastRandomName { get; set; } = string.Empty;
        public static List<SectorServerInfo> Servers { get; private set; } = new List<SectorServerInfo>();
        public static List<RoleBrief> Roles { get; private set; } = new List<RoleBrief>();

        public static void Init()
        {
            Screen = ScreenConst.Login;
            Loading = false;
            AccountId = string.Empty;
            LastRandomName = string.Empty;
            Roles = new List<RoleBrief>();
            Servers = new List<SectorServerInfo>
            {
                new SectorServerInfo { SectorId = 1, Name = "晨曦1服", WsUrl = "ws://127.0.0.1:20100/ws" },
                new SectorServerInfo { SectorId = 2, Name = "苍穹2服", WsUrl = "ws://127.0.0.1:20101/ws" },
            };

            LoginName = UIRuntimeHelper.GetPref(StorageKeyConst.LastLoginName, "hero1");
            PortalUrl = UIRuntimeHelper.GetPref(StorageKeyConst.LastPortalUrl, NetConst.DefaultPortalUrl);
            if (string.IsNullOrWhiteSpace(PortalUrl))
            {
                PortalUrl = NetConst.DefaultPortalUrl;
            }
        }

        public static void SaveCredentials(string name, string portal)
        {
            LoginName = name ?? string.Empty;
            PortalUrl = string.IsNullOrWhiteSpace(portal) ? NetConst.DefaultPortalUrl : portal;
            UIRuntimeHelper.SetPref(StorageKeyConst.LastLoginName, LoginName);
            UIRuntimeHelper.SetPref(StorageKeyConst.LastPortalUrl, PortalUrl);
        }

        public static SectorServerInfo GetSelectedServer()
        {
            for (int index = 0; index < Servers.Count; index++)
            {
                if (Servers[index].SectorId == SelectedSectorId)
                {
                    return Servers[index];
                }
            }
            return Servers.Count > 0 ? Servers[0] : new SectorServerInfo { SectorId = 1, Name = "晨曦1服", WsUrl = "ws://127.0.0.1:20100/ws" };
        }

        public static void SetServers(List<SectorServerInfo> servers)
        {
            if (servers != null && servers.Count > 0)
            {
                Servers = servers;
            }
        }

        public static void SetRoles(List<RoleBrief> roles)
        {
            Roles = roles ?? new List<RoleBrief>();
        }
    }
}
