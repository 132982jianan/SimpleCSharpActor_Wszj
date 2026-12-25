using Common.Di;
using Common.Http;
using Common.Modules.GameTime;
using Insight.Modules.GameTime.Model;
using Microsoft.AspNetCore.Http;

namespace Insight.Modules.GameTime.Controller;

/*
 功能：POST /api/game-time/update 控制器，推进全服分布式逻辑时钟并同步至所有节点。
 */
[HttpEndpoint(HttpVerb.Post, "/api/game-time/update")]
public sealed class UpdateTimeController : IHttpController<UpdateGameTimeRequest, UpdateGameTimeResponse>
{
    [Inject] private InsightTimeService _insightTimeService = null!;

    public Task<UpdateGameTimeResponse> HandleAsync(HttpContext httpContext, UpdateGameTimeRequest updateGameTimeRequest)
    {
        return _insightTimeService.UpdateGameTimeAsync(updateGameTimeRequest);
    }
}
