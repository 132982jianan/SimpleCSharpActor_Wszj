using System.Security.Cryptography;

namespace Common.Net;

/// <summary>
/// 服务端混合加密会话（100% 字节级兼容 SimpleRustActor / SimpleKtActor 与四端客户端）：
/// 1. 首帧接收客户端 X.509 SPKI DER RSA-1024 公钥 -> 随机 16 字节 AES-128 密钥并用 RSA/ECB/PKCS1Padding 回写；
/// 2. 握手完成后全部上下行业务帧均采用 AES-128-ECB/PKCS7 + varint32 分帧。
/// </summary>
public sealed class CryptSession
{
    private const int MaxFrameLength = 1024 * 1024;
    private byte[]? _aesKey;
    private readonly List<byte> _receiveBuffer = new();

    public bool IsHandshakeDone
    {
        get
        {
            return _aesKey is not null;
        }
    }

    /// <summary>喂入 WebSocket 二进制分片，返回可选握手回包及零或多条解密后的明文业务帧</summary>
    public (byte[]? HandshakeReply, List<byte[]> Payloads) FeedChunk(ReadOnlySpan<byte> chunkBytes)
    {
        for (var byteIndex = 0; byteIndex < chunkBytes.Length; byteIndex++)
        {
            _receiveBuffer.Add(chunkBytes[byteIndex]);
        }

        byte[]? handshakeReply = null;
        var payloads = new List<byte[]>();

        while (true)
        {
            var bufferSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_receiveBuffer);
            if (!Varint32Codec.TryReadFrame(bufferSpan, MaxFrameLength, out var frameBytes, out var consumedBytes))
            {
                break;
            }
            _receiveBuffer.RemoveRange(0, consumedBytes);

            if (_aesKey is null)
            {
                using var rsaAlgorithm = RSA.Create();
                rsaAlgorithm.ImportSubjectPublicKeyInfo(frameBytes, out _);
                var aesKey = RandomNumberGenerator.GetBytes(16);
                var encryptedKey = rsaAlgorithm.Encrypt(aesKey, RSAEncryptionPadding.Pkcs1);
                _aesKey = aesKey;
                handshakeReply = Varint32Codec.PrependVarint32(encryptedKey);
            }
            else
            {
                payloads.Add(DecryptPayload(frameBytes));
            }
        }

        return (handshakeReply, payloads);
    }

    /// <summary>使用协商后的 AES-128-ECB/PKCS7 加密明文并加 varint32 帧头</summary>
    public byte[] EncodeFrame(ReadOnlySpan<byte> plainBytes)
    {
        if (_aesKey is null)
        {
            throw new InvalidOperationException("AES 密钥尚未握手完成");
        }
        using var aesAlgorithm = Aes.Create();
        aesAlgorithm.Key = _aesKey;
        aesAlgorithm.Mode = CipherMode.ECB;
        aesAlgorithm.Padding = PaddingMode.PKCS7;
        var cipherBytes = aesAlgorithm.EncryptEcb(plainBytes, PaddingMode.PKCS7);
        return Varint32Codec.PrependVarint32(cipherBytes);
    }

    private byte[] DecryptPayload(byte[] cipherBytes)
    {
        if (_aesKey is null)
        {
            throw new InvalidOperationException("AES 密钥尚未握手完成");
        }
        using var aesAlgorithm = Aes.Create();
        aesAlgorithm.Key = _aesKey;
        aesAlgorithm.Mode = CipherMode.ECB;
        aesAlgorithm.Padding = PaddingMode.PKCS7;
        return aesAlgorithm.DecryptEcb(cipherBytes, PaddingMode.PKCS7);
    }
}
