using Common.Di;
using Common.Service;
using Common.Time;

namespace Common.Modules.GameTime;

/*
 功能：分布式逻辑时钟启动恢复与本地偏移应用对外唯一服务入口。
 */
public sealed class GameTimeService : IService
{
    [Inject] private GameTimeOffsetManager _offsetManager = null!;

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Core;
        }
    }

    /*
     功能：（各节点启动 -> GameTimeService）从 Redis 加载并恢复全集群当前生效的逻辑时钟偏移。
     */
    public Task<long> LoadOffsetAsync()
    {
        return _offsetManager.LoadOffsetFromRedisAsync();
    }

    /*
     功能：（DaemonRpcImpl -> GameTimeService）将全集群调时或归零偏移应用到本节点全局 GameClock。
     */
    public (bool Applied, long CurrentOffset, string Message) ApplyLocalOffset(long offsetMillis, bool forceReset)
    {
        return GameClock.Global.ApplyOffset(offsetMillis, forceReset);
    }
}
