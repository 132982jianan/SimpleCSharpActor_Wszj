using Common.Di;
using Common.Http;
using Insight.Modules.GameTime.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.GameTime.Controller;

/*
 功能：POST /api/game-time/reset 控制器，归零前清理过期棋谱并重置全服分布式逻辑时钟。
 */
[HttpEndpoint(HttpVerb.Post, "/api/game-time/reset")]
public sealed class ResetTimeController : IHttpController<ResetGameTimeRequest, ResetGameTimeResponse>
{
    [Inject] private InsightTimeService _insightTimeService = null!;

    public Task<ResetGameTimeResponse> HandleAsync(HttpContext httpContext, ResetGameTimeRequest resetGameTimeRequest)
    {
        return _insightTimeService.ResetGameTimeAsync(resetGameTimeRequest);
    }
}
