using System.Text;
using Common.Proto;
using Google.Protobuf;
using Grpc.Core;
using Proto;
using Serilog;
using Serilog.Events;

namespace Common.Log;

/// <summary>
/// 统一全链路结构化通信日志工具（1:1 对齐 SimpleKtActor MsgLog.kt）：
/// - 客户端 WebSocket 收发：[RECV][accountId][roleId] / [SEND][accountId][roleId]
/// - HTTP 接口请求响应：[HTTP] / [HTTP-ERR]
/// - 跨节点 gRPC 调用链：[RPC-SEND][from -> to] / [RPC-RECV][from -> to] / [RPC-ERR]
/// - 进程内 Actor 邮箱流向：[ACTOR-RECV][from -> to] / [ACTOR-SEND][from -> to] / [ACTOR-ERR]
/// </summary>
public static class MsgLog
{
    private const string EmptyIdentity = "-";
    private const int MaxDetailLogBytes = 4096;

    private static readonly JsonFormatter CompactJsonFormatter = new(
        new JsonFormatter.Settings(formatDefaultValues: false));

    public static LogEventLevel ResolveClientMsgLogLevel(MsgId msgId)
    {
        if (msgId is MsgId.MsgHeartBeatReq or MsgId.MsgHeartBeatResp or MsgId.MsgNone)
        {
            return LogEventLevel.Verbose;
        }
        return LogEventLevel.Information;
    }

    public static LogEventLevel ResolveRpcLogLevel(string shortMethodName)
    {
        if (string.Equals(shortMethodName, "DaemonRpcService/NodeStatus", StringComparison.Ordinal))
        {
            return LogEventLevel.Debug;
        }
        return LogEventLevel.Information;
    }

    public static LogEventLevel ResolveActorLogLevel(string protoName)
    {
        switch (protoName)
        {
            case "MapTickAsk":
            case "SessionClientMsgAsk":
            case "AccountClientMsgAsk":
            case "PlayerClientMsgAsk":
            case "SessionPushAsk":
            case "PlayerHeartbeatAsk":
            case "AccountHeartbeatAsk":
                return LogEventLevel.Verbose;
            case "SessionConnectedAsk":
            case "SessionDisconnectedAsk":
            case "PlayerSaveProfileAsk":
                return LogEventLevel.Debug;
            default:
                return LogEventLevel.Information;
        }
    }

    // ==================== Client WebSocket ([RECV] / [SEND]) ====================

    public static void LogClientRecv(
        string? accountId,
        long roleId,
        MsgId msgId,
        IMessage? parsedMessage,
        int bodyByteLength)
    {
        var logLevel = ResolveClientMsgLogLevel(msgId);
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatClientMessageLine("RECV", accountId, roleId, msgId, parsedMessage, bodyByteLength);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogClientRecvInvalid(string? accountId, long roleId, MsgId msgId, int bodyByteLength)
    {
        Serilog.Log.Warning(
            "[RECV][{AccountId}][{RoleId}] {MsgId} size={Size} (invalid_proto)",
            FormatAccountTag(accountId),
            FormatRoleTag(roleId),
            msgId,
            bodyByteLength);
    }

    public static void LogClientSend(
        string? accountId,
        long roleId,
        MsgId msgId,
        IMessage? parsedMessage,
        int bodyByteLength)
    {
        if (msgId == MsgId.MsgNone)
        {
            return;
        }
        var logLevel = ResolveClientMsgLogLevel(msgId);
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatClientMessageLine("SEND", accountId, roleId, msgId, parsedMessage, bodyByteLength);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogClientSendBytes(string? accountId, long roleId, MsgId msgId, ByteString bodyBytes)
    {
        if (msgId == MsgId.MsgNone)
        {
            return;
        }
        var logLevel = ResolveClientMsgLogLevel(msgId);
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var bodyByteLength = bodyBytes.Length;
        var parsedMessage = bodyByteLength <= MaxDetailLogBytes
            ? ClientMessageRegistry.TryParseMessage(msgId, bodyBytes)
            : null;
        var formattedLine = FormatClientMessageLine("SEND", accountId, roleId, msgId, parsedMessage, bodyByteLength);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    // ==================== HTTP ([HTTP] / [HTTP-ERR]) ====================

    public static void LogHttp(
        string httpMethod,
        string requestPath,
        int statusCode,
        long costMillis,
        string requestParams,
        string responseBody)
    {
        if (!Serilog.Log.IsEnabled(LogEventLevel.Information))
        {
            return;
        }
        var formattedLine =
            $"[HTTP] {httpMethod} {requestPath} status={statusCode} cost={costMillis}ms " +
            $"req={TruncateText(requestParams)} resp={TruncateText(responseBody)}";
        if (statusCode < 400)
        {
            Serilog.Log.Information("{TraceLine}", formattedLine);
        }
        else
        {
            Serilog.Log.Warning("{TraceLine}", formattedLine);
        }
    }

    public static void LogHttpError(
        string httpMethod,
        string requestPath,
        int statusCode,
        long costMillis,
        string requestParams,
        Exception exception)
    {
        var errorDetail = string.IsNullOrWhiteSpace(exception.Message)
            ? exception.GetType().Name
            : $"{exception.GetType().Name}: {exception.Message}";
        var formattedLine =
            $"[HTTP-ERR] {httpMethod} {requestPath} status={statusCode} cost={costMillis}ms " +
            $"req={TruncateText(requestParams)} err={errorDetail}";
        Serilog.Log.Warning("{TraceLine}", formattedLine);
    }

    // ==================== gRPC ([RPC-SEND] / [RPC-RECV] / [RPC-ERR]) ====================

    public static void LogRpcSend(
        LogEventLevel logLevel,
        string fromOrigin,
        string toEndpoint,
        object? payload,
        long? costMillis)
    {
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatFlowLine("RPC-SEND", fromOrigin, toEndpoint, payload, costMillis, includeBody: true);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogRpcRecv(
        LogEventLevel logLevel,
        string fromOrigin,
        string toEndpoint,
        object? payload,
        long? costMillis)
    {
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatFlowLine("RPC-RECV", fromOrigin, toEndpoint, payload, costMillis, includeBody: true);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogRpcError(
        string fromOrigin,
        string toEndpoint,
        long costMillis,
        StatusCode statusCode,
        string? detail)
    {
        var detailSuffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : $" desc={detail}";
        Serilog.Log.Warning(
            "[RPC-ERR][{From} -> {To}] cost={Cost}ms status={Status}{Detail}",
            FormatOriginTag(fromOrigin),
            FormatOriginTag(toEndpoint),
            costMillis,
            statusCode,
            detailSuffix);
    }

    // ==================== Actor ([ACTOR-RECV] / [ACTOR-SEND] / [ACTOR-ERR]) ====================

    public static void LogActorRecv(
        string fromOrigin,
        string targetActorOrigin,
        IMessage askMessage,
        bool includeBody)
    {
        var protoName = askMessage.GetType().Name;
        var logLevel = ResolveActorLogLevel(protoName);
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatFlowLine("ACTOR-RECV", fromOrigin, targetActorOrigin, askMessage, null, includeBody);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogActorSend(
        string actorOrigin,
        string callerOrigin,
        string askName,
        IMessage answerMessage,
        long costMillis,
        bool includeBody)
    {
        var logLevel = ResolveActorLogLevel(askName);
        if (!Serilog.Log.IsEnabled(logLevel))
        {
            return;
        }
        var formattedLine = FormatFlowLine("ACTOR-SEND", actorOrigin, callerOrigin, answerMessage, costMillis, includeBody);
        Serilog.Log.Write(logLevel, "{TraceLine}", formattedLine);
    }

    public static void LogActorError(
        string fromOrigin,
        string targetActorOrigin,
        string askName,
        long costMillis,
        string errorMessage)
    {
        Serilog.Log.Warning(
            "[ACTOR-ERR][{From} -> {To}] {Ask} cost={Cost}ms err={Err}",
            FormatOriginTag(fromOrigin),
            FormatOriginTag(targetActorOrigin),
            askName,
            costMillis,
            errorMessage);
    }

    // ==================== Formatting Helpers ====================

    private static string FormatClientMessageLine(
        string directionTag,
        string? accountId,
        long roleId,
        MsgId msgId,
        IMessage? parsedMessage,
        int bodyByteLength)
    {
        var prefix = $"[{directionTag}][{FormatAccountTag(accountId)}][{FormatRoleTag(roleId)}] {msgId} size={bodyByteLength}";
        if (parsedMessage is null || bodyByteLength > MaxDetailLogBytes)
        {
            return prefix;
        }
        return $"{prefix} msg={FormatProtoSafe(parsedMessage)}";
    }

    private static string FormatFlowLine(
        string directionTag,
        string fromOrigin,
        string toOrigin,
        object? payload,
        long? costMillis,
        bool includeBody)
    {
        var lineBuilder = new StringBuilder();
        lineBuilder.Append('[')
            .Append(directionTag)
            .Append("][")
            .Append(FormatOriginTag(fromOrigin))
            .Append(" -> ")
            .Append(FormatOriginTag(toOrigin))
            .Append(']');

        if (payload is not null)
        {
            var payloadName = payload.GetType().Name;
            if (!string.IsNullOrEmpty(payloadName))
            {
                lineBuilder.Append(' ').Append(payloadName);
            }
        }
        if (costMillis.HasValue)
        {
            lineBuilder.Append(" cost=").Append(costMillis.Value).Append("ms");
        }
        AppendPayloadDetail(lineBuilder, payload, includeBody);
        return lineBuilder.ToString();
    }

    private static void AppendPayloadDetail(StringBuilder lineBuilder, object? payload, bool includeBody)
    {
        if (payload is null)
        {
            return;
        }
        if (payload is IMessage protoMessage)
        {
            var payloadSize = protoMessage.CalculateSize();
            lineBuilder.Append(" size=").Append(payloadSize);
            if (includeBody && payloadSize >= 0 && payloadSize <= MaxDetailLogBytes)
            {
                lineBuilder.Append(" msg=").Append(FormatProtoSafe(protoMessage));
            }
            return;
        }
        if (includeBody)
        {
            lineBuilder.Append(" payload=").Append(payload);
        }
    }

    private static string FormatProtoSafe(IMessage protoMessage)
    {
        try
        {
            var jsonText = CompactJsonFormatter.Format(protoMessage);
            return TruncateText(jsonText);
        }
        catch (Exception exception)
        {
            return $"{{\"formatError\":\"{exception.Message}\"}}";
        }
    }

    private static string FormatAccountTag(string? accountId)
    {
        return string.IsNullOrWhiteSpace(accountId) ? EmptyIdentity : accountId;
    }

    private static string FormatRoleTag(long roleId)
    {
        return roleId <= 0L ? EmptyIdentity : roleId.ToString();
    }

    private static string FormatOriginTag(string? origin)
    {
        return string.IsNullOrWhiteSpace(origin) ? EmptyIdentity : origin;
    }

    private static string TruncateText(string rawText)
    {
        if (string.IsNullOrEmpty(rawText))
        {
            return "{}";
        }
        if (rawText.Length <= MaxDetailLogBytes)
        {
            return rawText;
        }
        return $"{rawText[..MaxDetailLogBytes]}...(truncated,len={rawText.Length})";
    }
}
