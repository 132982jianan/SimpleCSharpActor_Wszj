using Google.Protobuf;
using Proto;

namespace Common.Proto;

/// <summary>客户端消息类型 <-> MsgId 自动推导与解析注册表（启动期反射扫描 MsgId 全量自动映射，零手工维护）</summary>
public static class ClientMessageRegistry
{
    private static readonly Dictionary<Type, MsgId> OutboundMap;
    private static readonly Dictionary<MsgId, MessageParser> ParserMap;

    static ClientMessageRegistry()
    {
        var outboundMap = new Dictionary<Type, MsgId>();
        var parserMap = new Dictionary<MsgId, MessageParser>();
        var protoAssembly = typeof(MsgId).Assembly;

        foreach (var msgId in Enum.GetValues<MsgId>())
        {
            var rawId = (int)msgId;
            if (rawId <= 0)
            {
                continue;
            }
            var enumName = msgId.ToString();
            if (!enumName.StartsWith("Msg", StringComparison.Ordinal))
            {
                continue;
            }
            var messageTypeName = $"Proto.{enumName[3..]}";
            var messageType = protoAssembly.GetType(messageTypeName);
            if (messageType is null || !typeof(IMessage).IsAssignableFrom(messageType))
            {
                continue;
            }
            if (rawId % 2 == 0)
            {
                outboundMap[messageType] = msgId;
            }
            var parserProperty = messageType.GetProperty("Parser");
            if (parserProperty?.GetValue(null) is MessageParser messageParser)
            {
                parserMap[msgId] = messageParser;
            }
        }

        OutboundMap = outboundMap;
        ParserMap = parserMap;
    }

    public static MsgId ResolveMsgId(IMessage protoMessage)
    {
        if (OutboundMap.TryGetValue(protoMessage.GetType(), out var msgId))
        {
            return msgId;
        }
        throw new InvalidOperationException($"未在 ClientMessageRegistry 中登记下行消息类型: {protoMessage.GetType().Name}");
    }

    public static IMessage? TryParseMessage(MsgId msgId, ByteString bodyBytes)
    {
        if (!ParserMap.TryGetValue(msgId, out var messageParser))
        {
            return null;
        }
        try
        {
            return messageParser.ParseFrom(bodyBytes);
        }
        catch
        {
            return null;
        }
    }

    public static IMessage? TryParseMessage(MsgId msgId, byte[] bodyBytes)
    {
        if (!ParserMap.TryGetValue(msgId, out var messageParser))
        {
            return null;
        }
        try
        {
            return messageParser.ParseFrom(bodyBytes);
        }
        catch
        {
            return null;
        }
    }

    public static byte[] EncodeClientPacket(IMessage protoMessage)
    {
        var msgId = ResolveMsgId(protoMessage);
        return EncodeClientPacket(msgId, protoMessage.ToByteArray());
    }

    public static byte[] EncodeClientPacket(MsgId msgId, byte[] bodyBytes)
    {
        var clientPacket = new ClientMsg
        {
            MsgId = msgId,
            Body = ByteString.CopyFrom(bodyBytes)
        };
        return clientPacket.ToByteArray();
    }
}
