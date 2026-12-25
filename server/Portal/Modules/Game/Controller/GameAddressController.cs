using Common.Di;
using Common.Http;
using Microsoft.AspNetCore.Http;
using Portal.Modules.Game.Model;

namespace Portal.Modules.Game.Controller;

/*
 功能：GET /game 控制器，轮询返回可用 Game 公网 WebSocket 地址。
 */
[HttpEndpoint(HttpVerb.Get, "/game")]
public sealed class GameAddressController : IHttpController<GameAddressRequest, GameAddressResponse>
{
    [Inject] private GameRouteService _gameRouteService = null!;

    public Task<GameAddressResponse> HandleAsync(HttpContext httpContext, GameAddressRequest gameAddressRequest)
    {
        return Task.FromResult(_gameRouteService.SelectGameAddress(gameAddressRequest));
    }
}
