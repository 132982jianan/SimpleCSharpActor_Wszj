using Common.Di;
using Common.Modules.GameTime;
using Common.Service;
using Insight.Modules.GameTime.Manager;
using Insight.Modules.GameTime.Model;

namespace Insight.Modules.GameTime;

/*
 功能：Insight 分布式逻辑时钟查询、推进与重置对外唯一服务入口。
 */
public sealed class InsightTimeService : IService
{
    [Inject] private InsightTimeManager _insightTimeManager = null!;

    /*
     功能：（运维 HTTP -> Insight.InsightTimeService）查询当前集群逻辑时钟、系统时钟与偏移快照。
     */
    public GameTimeResponse GetCurrentTime(GameTimeRequest gameTimeRequest)
    {
        return _insightTimeManager.GetCurrentTime();
    }

    /*
     功能：（运维 HTTP -> Insight.InsightTimeService）执行全集群逻辑时钟推进或设定操作。
     */
    public Task<UpdateGameTimeResponse> UpdateGameTimeAsync(UpdateGameTimeRequest updateGameTimeRequest)
    {
        return _insightTimeManager.UpdateGameTimeAsync(updateGameTimeRequest);
    }

    /*
     功能：（运维 HTTP -> Insight.InsightTimeService）执行全集群逻辑时钟重置归零并返回重置响应。
     */
    public async Task<ResetGameTimeResponse> ResetGameTimeAsync(ResetGameTimeRequest resetGameTimeRequest)
    {
        // 1. 复用统一调时入口下发 RESET 归零操作
        var updateGameTimeResponse = await _insightTimeManager.UpdateGameTimeAsync(new UpdateGameTimeRequest
        {
            Operation = "RESET"
        });

        // 2. 将通用调时结果转换为重置响应结构返回
        return ResetGameTimeResponse.From(updateGameTimeResponse);
    }
}
