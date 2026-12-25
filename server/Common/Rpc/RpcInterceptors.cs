using System.Diagnostics;
using Common.Log;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Common.Rpc;

/// <summary>gRPC 服务端统一拦截器：负责未就绪闸门拦截、x-source-origin 调用源透传与 [RPC-RECV] / [RPC-SEND] / [RPC-ERR] 链路日志</summary>
public sealed class RpcServerInterceptor : Interceptor
{
    public const string SourceOriginHeader = RpcLogHeaders.SourceOriginHeader;

    private readonly Func<bool> _isReady;

    public RpcServerInterceptor(Func<bool> isReadyPredicate)
    {
        _isReady = isReadyPredicate;
    }

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext serverCallContext,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var fullMethodName = serverCallContext.Method;
        var isIgnoredMethod = RpcLogHeaders.IsIgnoredMethod(fullMethodName);

        if (!isIgnoredMethod && !_isReady())
        {
            throw new RpcException(new Status(StatusCode.Unavailable, "节点尚未完成启动就绪校验"));
        }

        if (isIgnoredMethod)
        {
            return await continuation(request, serverCallContext);
        }

        var sourceOrigin = serverCallContext.RequestHeaders.GetValue(SourceOriginHeader);
        if (string.IsNullOrWhiteSpace(sourceOrigin))
        {
            sourceOrigin = "-";
        }

        var shortMethodName = RpcLogHeaders.FormatMethodName(fullMethodName);
        var selfEndpoint = RpcLogHeaders.FormatEndpoint(RpcLogHeaders.CurrentNodeName(), shortMethodName);
        var rpcServicePrefix = RpcLogHeaders.ExtractServicePrefix(fullMethodName);
        var logLevel = MsgLog.ResolveRpcLogLevel(shortMethodName);
        var stopwatch = Stopwatch.StartNew();

        using var originScope = CallOrigin.Scope(sourceOrigin, rpcServicePrefix);
        MsgLog.LogRpcRecv(logLevel, sourceOrigin, selfEndpoint, request, null);
        try
        {
            var responseMessage = await continuation(request, serverCallContext);
            stopwatch.Stop();
            MsgLog.LogRpcSend(logLevel, selfEndpoint, sourceOrigin, responseMessage, stopwatch.ElapsedMilliseconds);
            return responseMessage;
        }
        catch (RpcException rpcException)
        {
            stopwatch.Stop();
            MsgLog.LogRpcError(selfEndpoint, sourceOrigin, stopwatch.ElapsedMilliseconds, rpcException.StatusCode, rpcException.Status.Detail);
            throw;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            MsgLog.LogRpcError(selfEndpoint, sourceOrigin, stopwatch.ElapsedMilliseconds, StatusCode.Internal, exception.Message);
            throw;
        }
    }
}
