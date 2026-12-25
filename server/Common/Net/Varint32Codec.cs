namespace Common.Net;

/// <summary>Protobuf 标准 Base-128 Varint32 分帧编解码器（与 Netty ProtobufVarint32 及 Rust/Vue/Unity/Cocos 100% 兼容）</summary>
public static class Varint32Codec
{
    public static byte[] PrependVarint32(ReadOnlySpan<byte> payloadBytes)
    {
        Span<byte> headerBuffer = stackalloc byte[5];
        var headerLength = WriteVarint32(headerBuffer, (uint)payloadBytes.Length);
        var framedBytes = new byte[headerLength + payloadBytes.Length];
        headerBuffer[..headerLength].CopyTo(framedBytes);
        payloadBytes.CopyTo(framedBytes.AsSpan(headerLength));
        return framedBytes;
    }

    public static int WriteVarint32(Span<byte> destination, uint value)
    {
        var writeIndex = 0;
        while (value >= 0x80)
        {
            destination[writeIndex++] = (byte)((value & 0x7F) | 0x80);
            value >>= 7;
        }
        destination[writeIndex++] = (byte)value;
        return writeIndex;
    }

    /// <summary>尝试从缓冲区读取一帧完整的 varint32 前缀消息；半包返回 false，超长或非法抛异常</summary>
    public static bool TryReadFrame(ReadOnlySpan<byte> buffer, int maxFrameLength, out byte[] frameBytes, out int consumedBytes)
    {
        frameBytes = Array.Empty<byte>();
        consumedBytes = 0;

        uint frameLength = 0;
        var bitShift = 0;
        var headerLength = 0;

        for (var byteIndex = 0; byteIndex < Math.Min(buffer.Length, 5); byteIndex++)
        {
            var currentByte = buffer[byteIndex];
            frameLength |= (uint)(currentByte & 0x7F) << bitShift;
            headerLength = byteIndex + 1;
            if ((currentByte & 0x80) == 0)
            {
                if (frameLength > (uint)maxFrameLength)
                {
                    throw new InvalidDataException($"帧长度超限: length={frameLength}, max={maxFrameLength}");
                }
                var totalLength = headerLength + (int)frameLength;
                if (buffer.Length < totalLength)
                {
                    return false;
                }
                frameBytes = buffer.Slice(headerLength, (int)frameLength).ToArray();
                consumedBytes = totalLength;
                return true;
            }
            bitShift += 7;
        }

        if (buffer.Length >= 5)
        {
            throw new InvalidDataException("无效的 varint32 帧头（超过 5 字节）");
        }
        return false;
    }
}
