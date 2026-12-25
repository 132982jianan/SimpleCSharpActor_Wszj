using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.RedPoint
{
    /*
     功能：红点系统状态树（参考 work_wushen_client RedPoint），集中维护任务/成就/签到/天赋/邮件红点计数并广播刷新事件。
     */
    public static class RedPointTree
    {
        public const int ModuleQuest = 1;
        public const int ModuleAchievement = 2;
        public const int ModuleSignIn = 3;
        public const int ModuleTalent = 4;

        private static readonly Dictionary<int, int> Counts = new Dictionary<int, int>();

        public static void ApplyServerSync(RedPointSyncPush syncPush)
        {
            if (syncPush == null || syncPush.RedPoints == null)
            {
                return;
            }
            for (int index = 0; index < syncPush.RedPoints.Count; index++)
            {
                IntPair entry = syncPush.RedPoints[index];
                Counts[entry.Key] = (int)entry.Value;
            }
            EventBus.Emit(EventConst.RedPointUpdatedEvent);
        }

        public static int GetCount(int moduleKey)
        {
            return Counts.TryGetValue(moduleKey, out int value) ? value : 0;
        }

        public static int GetTotalCount()
        {
            int sum = 0;
            foreach (KeyValuePair<int, int> pair in Counts)
            {
                if (pair.Value > 0)
                {
                    sum += pair.Value;
                }
            }
            return sum;
        }

        public static void Clear()
        {
            Counts.Clear();
            EventBus.Emit(EventConst.RedPointUpdatedEvent);
        }
    }
}
