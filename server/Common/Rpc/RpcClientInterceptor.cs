using System.Diagnostics;
using Common.Log;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Serilog.Events;

namespace Common.Rpc;

/// <summary>gRPC 客户端全链路日志拦截器：透传 x-source-origin 并记录 [RPC-SEND] / [RPC-RECV] / [RPC-ERR]</summary>
public sealed class RpcClientInterceptor : Interceptor
{
    private readonly string _targetNodeName;

    public RpcClientInterceptor(string targetNodeName)
    {
        _targetNodeName = targetNodeName;
    }

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var fullMethodName = context.Method.FullName;
        if (RpcLogHeaders.IsIgnoredMethod(fullMethodName))
        {
            return continuation(request, context);
        }

        var existingHeaders = context.Options.Headers;
        var sourceOrigin = existingHeaders?.GetValue(RpcLogHeaders.SourceOriginHeader);
        if (string.IsNullOrWhiteSpace(sourceOrigin))
        {
            sourceOrigin = CallOrigin.CurrentOrNodeName();
            var updatedHeaders = new Metadata();
            if (existingHeaders is not null)
            {
                foreach (var headerEntry in existingHeaders)
                {
                    updatedHeaders.Add(headerEntry);
                }
            }
            updatedHeaders.Add(RpcLogHeaders.SourceOriginHeader, sourceOrigin);
            context = new ClientInterceptorContext<TRequest, TResponse>(
                context.Method,
                context.Host,
                context.Options.WithHeaders(updatedHeaders));
        }

        var shortMethodName = RpcLogHeaders.FormatMethodName(fullMethodName);
        var targetEndpoint = RpcLogHeaders.FormatEndpoint(_targetNodeName, shortMethodName);
        var logLevel = MsgLog.ResolveRpcLogLevel(shortMethodName);

        MsgLog.LogRpcSend(logLevel, sourceOrigin, targetEndpoint, request, null);

        var stopwatch = Stopwatch.StartNew();
        var innerCall = continuation(request, context);
        var loggedResponseTask = AwaitAndLogResponseAsync(
            innerCall.ResponseAsync,
            logLevel,
            sourceOrigin,
            targetEndpoint,
            stopwatch);

        return new AsyncUnaryCall<TResponse>(
            loggedResponseTask,
            innerCall.ResponseHeadersAsync,
            innerCall.GetStatus,
            innerCall.GetTrailers,
            innerCall.Dispose);
    }

    private static async Task<TResponse> AwaitAndLogResponseAsync<TResponse>(
        Task<TResponse> responseTask,
        LogEventLevel logLevel,
        string sourceOrigin,
        string targetEndpoint,
        Stopwatch stopwatch)
    {
        try
        {
            var responseMessage = await responseTask.ConfigureAwait(false);
            stopwatch.Stop();
            MsgLog.LogRpcRecv(logLevel, targetEndpoint, sourceOrigin, responseMessage, stopwatch.ElapsedMilliseconds);
            return responseMessage;
        }
        catch (RpcException rpcException)
        {
            stopwatch.Stop();
            MsgLog.LogRpcError(sourceOrigin, targetEndpoint, stopwatch.ElapsedMilliseconds, rpcException.StatusCode, rpcException.Status.Detail);
            throw;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            MsgLog.LogRpcError(sourceOrigin, targetEndpoint, stopwatch.ElapsedMilliseconds, StatusCode.Unknown, exception.Message);
            throw;
        }
    }
}
