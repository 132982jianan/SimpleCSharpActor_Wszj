using Microsoft.AspNetCore.Http;

namespace Common.Http;

/// <summary>HTTP 控制器非泛型基接口（用于 HttpServer 统一登记与启动路由防重校验）</summary>
public interface IHttpController
{
}

/// <summary>强类型 Req/Resp 一一对应的 HTTP 控制器接口（对标 Kotlin IResourceHandler&lt;Path, Req, Resp&gt;）</summary>
public interface IHttpController<in TReq, TResp> : IHttpController
    where TReq : class, new()
    where TResp : class
{
    Task<TResp> HandleAsync(HttpContext httpContext, TReq request);
}
