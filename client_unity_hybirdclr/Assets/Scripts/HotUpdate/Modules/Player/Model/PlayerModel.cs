using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Player
{
    /*
     功能：本地主角完整档案、多货币、基础属性与技能列表数据模型。
     */
    public static class PlayerModel
    {
        public static RoleDetail Role { get; private set; }
        public static int SectorId { get; private set; }
        public static bool IsCrossServer { get; private set; }
        public static readonly Dictionary<int, long> Currencies = new Dictionary<int, long>();

        public static long RoleId
        {
            get { return Role != null ? Role.RoleId : 0L; }
        }

        public static void SetDetail(RoleDetail detail, int sectorId, bool isCrossServer)
        {
            Role = detail;
            if (sectorId > 0)
            {
                SectorId = sectorId;
            }
            IsCrossServer = isCrossServer;
            Currencies.Clear();
            if (detail != null && detail.Currencies != null)
            {
                for (int index = 0; index < detail.Currencies.Count; index++)
                {
                    CurrencyEntry entry = detail.Currencies[index];
                    Currencies[entry.CurrencyType] = entry.Amount;
                }
            }
        }

        public static void ApplyCurrencyUpdate(CurrencyUpdatePush push)
        {
            if (push == null || push.Currencies == null)
            {
                return;
            }
            for (int index = 0; index < push.Currencies.Count; index++)
            {
                CurrencyEntry entry = push.Currencies[index];
                Currencies[entry.CurrencyType] = entry.Amount;
            }
        }

        public static long GetCurrency(CurrencyType currencyType)
        {
            return Currencies.TryGetValue((int)currencyType, out long amount) ? amount : 0L;
        }

        public static int GetPrimaryAttackSkillId()
        {
            if (Role != null && Role.Skills != null && Role.Skills.Count > 0)
            {
                return Role.Skills[0].SkillId;
            }
            return 101;
        }

        public static void Clear()
        {
            Role = null;
            SectorId = 0;
            IsCrossServer = false;
            Currencies.Clear();
        }
    }
}
