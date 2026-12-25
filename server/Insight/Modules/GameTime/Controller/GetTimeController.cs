using Common.Di;
using Common.Http;
using Insight.Modules.GameTime.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.GameTime.Controller;

/*
 功能：GET /api/game-time 控制器，查询当前分布式逻辑时钟与偏移量。
 */
[HttpEndpoint(HttpVerb.Get, "/api/game-time")]
public sealed class GetTimeController : IHttpController<GameTimeRequest, GameTimeResponse>
{
    [Inject] private InsightTimeService _insightTimeService = null!;

    public Task<GameTimeResponse> HandleAsync(HttpContext httpContext, GameTimeRequest gameTimeRequest)
    {
        return Task.FromResult(_insightTimeService.GetCurrentTime(gameTimeRequest));
    }
}
