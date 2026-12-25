namespace Common.Http;

/// <summary>HTTP 请求动词枚举</summary>
public enum HttpVerb
{
    Get,
    Post,
    Put,
    Delete
}

/*
 功能：声明 HTTP 控制器路由与请求方法特性（对标 Kotlin @HttpEndpoint + @Resource）。
 */
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class HttpEndpointAttribute : Attribute
{
    public HttpVerb Verb { get; }
    public string Route { get; }
    public string[] AliasRoutes { get; }

    public HttpEndpointAttribute(HttpVerb verb, string route, params string[] aliasRoutes)
    {
        Verb = verb;
        Route = route;
        AliasRoutes = aliasRoutes ?? Array.Empty<string>();
    }
}
