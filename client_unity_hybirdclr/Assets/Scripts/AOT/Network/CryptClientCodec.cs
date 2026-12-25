using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using SimpleRustActor.AOT.Constant;

namespace SimpleRustActor.AOT.Network
{
    /*
     功能：客户端混合加密与 varint32 分帧编解码器（与 Rust 服务端 CryptSession 字节级对齐），
          负责 RSA-1024 公钥握手、RSAES-PKCS1-V1_5 解密 AES 密钥以及 AES-128-ECB/PKCS7 全帧加解密。
     */
    public sealed class CryptClientCodec : IDisposable
    {
        private RSA _rsa;
        private byte[] _aesKey;
        private readonly List<byte> _recvBuffer = new List<byte>(NetConst.InitialRecvBufferSize);

        public bool IsHandshakeDone => _aesKey != null;

        /// <summary>生成 1024-bit RSA 密钥对并构建带 varint32 包头的 SPKI DER 握手首帧</summary>
        public byte[] CreateHandshakeFrame()
        {
            // 1. 释放旧密钥并重新生成 RSA-1024 密钥对
            _rsa?.Dispose();
            _rsa = RSA.Create(NetConst.RsaKeySizeBits);

            // 2. 导出公钥编码为 X.509 SPKI DER 并附加 varint32 长度前缀
            RSAParameters pub = _rsa.ExportParameters(false);
            byte[] spkiDer = EncodeRsaPublicKeySpkiDer(pub);
            return PrependVarint32(spkiDer);
        }

        /// <summary>使用协商好的 AES-128 密钥加密明文业务包并附加 varint32 包头</summary>
        public byte[] EncodeFrame(byte[] plainBytes)
        {
            // 1. 校验 AES 会话密钥已完成握手协商
            if (_aesKey == null)
            {
                throw new InvalidOperationException("AES 密钥尚未完成握手，无法发送加密帧");
            }

            // 2. 执行 AES-128-ECB/PKCS7 加密并添加 varint32 帧头
            byte[] encrypted = AesEcbEncrypt(plainBytes ?? Array.Empty<byte>(), _aesKey);
            return PrependVarint32(encrypted);
        }

        /// <summary>喂入 WebSocket 原始二进制块，处理粘包/半包并产出解密后的明文业务帧</summary>
        public void FeedChunk(byte[] chunk, int count, out bool handshakeJustFinished, List<byte[]> outPayloads)
        {
            // 1. 将本次收到的二进制切片追加至粘包重组缓冲
            handshakeJustFinished = false;
            if (chunk != null && count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    _recvBuffer.Add(chunk[i]);
                }
            }

            // 2. 循环拆解完整的 varint32 帧：首帧 RSA 解密获取 AES 密钥，后续帧 AES 解密输出明文
            while (TryReadVarint32Frame(_recvBuffer, out byte[] frameBody))
            {
                if (_aesKey == null)
                {
                    if (_rsa == null)
                    {
                        throw new InvalidOperationException("缺少 RSA 密钥对");
                    }

                    byte[] rawAesKey = _rsa.Decrypt(frameBody, RSAEncryptionPadding.Pkcs1);
                    if (rawAesKey.Length != NetConst.AesKeyByteLength)
                    {
                        throw new InvalidDataException($"非法 AES 密钥长度: {rawAesKey.Length}");
                    }

                    _aesKey = rawAesKey;
                    handshakeJustFinished = true;
                    continue;
                }

                byte[] plain = AesEcbDecrypt(frameBody, _aesKey);
                outPayloads.Add(plain);
            }
        }

        /// <summary>释放 RSA 密钥、AES 密钥与接收缓冲</summary>
        public void Dispose()
        {
            // 1. 释放托管 RSA 实例、清空会话密钥与接收缓冲
            _rsa?.Dispose();
            _rsa = null;
            _aesKey = null;
            _recvBuffer.Clear();
        }

        /// <summary>执行 AES-128-ECB/PKCS7 加密（供本地闭环自检复用）</summary>
        public static byte[] AesEcbEncrypt(byte[] plain, byte[] key)
        {
            // 1. 创建 AES-128-ECB/PKCS7 加密器并执行完整明文块加密
            using (var aes = Aes.Create())
            {
                aes.KeySize = NetConst.AesKeySizeBits;
                aes.BlockSize = NetConst.AesBlockSizeBits;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;

                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                {
                    return encryptor.TransformFinalBlock(plain, 0, plain.Length);
                }
            }
        }

        /// <summary>执行 AES-128-ECB/PKCS7 解密</summary>
        public static byte[] AesEcbDecrypt(byte[] cipher, byte[] key)
        {
            // 1. 创建 AES-128-ECB/PKCS7 解密器并还原原始明文字节
            using (var aes = Aes.Create())
            {
                aes.KeySize = NetConst.AesKeySizeBits;
                aes.BlockSize = NetConst.AesBlockSizeBits;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;

                using (ICryptoTransform decryptor = aes.CreateDecryptor())
                {
                    return decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                }
            }
        }

        /// <summary>为载荷附加 Protobuf 兼容的 varint32 长度前缀</summary>
        public static byte[] PrependVarint32(byte[] body)
        {
            // 1. 按 7-bit 变长编码规则将帧体长度写入头部缓冲
            uint value = (uint)body.Length;
            var header = new byte[NetConst.MaxVarint32Bytes];
            int headerLen = 0;
            while (true)
            {
                if ((value & ~0x7Fu) == 0)
                {
                    header[headerLen++] = (byte)value;
                    break;
                }
                header[headerLen++] = (byte)((value & 0x7Fu) | 0x80u);
                value >>= 7;
            }

            // 2. 拼接 varint32 长度头与原始帧体并返回完整帧
            var output = new byte[headerLen + body.Length];
            Buffer.BlockCopy(header, 0, output, 0, headerLen);
            Buffer.BlockCopy(body, 0, output, headerLen, body.Length);
            return output;
        }

        /// <summary>尝试从缓冲区头部拆解一帧完整的 varint32 帧体</summary>
        public static bool TryReadVarint32Frame(List<byte> buf, out byte[] body)
        {
            // 1. 扫描前若干字节解析 varint32 长度头，半包时返回 false 等待后续数据
            body = null;
            int length = 0;
            int shift = 0;
            int headerBytes = 0;
            int maxScan = Math.Min(buf.Count, NetConst.MaxVarint32Bytes);

            for (int i = 0; i < maxScan; i++)
            {
                byte b = buf[i];
                length |= (b & 0x7F) << shift;
                headerBytes++;
                if ((b & 0x80) == 0)
                {
                    if (length < 0)
                    {
                        throw new InvalidDataException("非法的负 varint32 长度");
                    }
                    if (buf.Count < headerBytes + length)
                    {
                        return false;
                    }

                    // 2. 缓冲区长度充足时拷贝帧体并从头部移除已消费字节
                    body = new byte[length];
                    buf.CopyTo(headerBytes, body, 0, length);
                    buf.RemoveRange(0, headerBytes + length);
                    return true;
                }
                shift += 7;
            }

            // 3. 若已扫描满最大 varint32 字节仍未结束则抛出畸形帧异常
            if (buf.Count >= NetConst.MaxVarint32Bytes)
            {
                throw new InvalidDataException($"varint32 帧头超过 {NetConst.MaxVarint32Bytes} 字节上限");
            }
            return false;
        }

        /// <summary>纯托管 X.509 SubjectPublicKeyInfo (SPKI) DER 编码，跨 .NET Profile 稳定兼容</summary>
        private static byte[] EncodeRsaPublicKeySpkiDer(RSAParameters pub)
        {
            // 1. 将 RSA 模数与指数编码为 DER INTEGER 并封装为 RSAPublicKey SEQUENCE
            byte[] modulusDer = DerInteger(pub.Modulus);
            byte[] exponentDer = DerInteger(pub.Exponent);
            byte[] rsaPubKeySeq = DerSequence(modulusDer, exponentDer);

            // 2. 封装为 BIT STRING 并与 rsaEncryption OID 拼装为顶层 SPKI SEQUENCE
            byte[] bitString = DerBitString(rsaPubKeySeq);
            byte[] algoId =
            {
                0x30, 0x0D,
                0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01,
                0x05, 0x00
            };

            return DerSequence(algoId, bitString);
        }

        /// <summary>将无符号大端整数编码为 ASN.1 DER INTEGER 字节序列</summary>
        private static byte[] DerInteger(byte[] unsignedBigEndian)
        {
            // 1. 去除冗余前导零并判断最高位是否需要补 0x00 以避免被解析为负数
            int offset = 0;
            while (offset < unsignedBigEndian.Length - 1 && unsignedBigEndian[offset] == 0)
            {
                offset++;
            }

            int len = unsignedBigEndian.Length - offset;
            bool needLeadingZero = (unsignedBigEndian[offset] & 0x80) != 0;
            int contentLen = len + (needLeadingZero ? 1 : 0);

            // 2. 依次写入 Tag(0x02)、DER 长度、可选前导零与整数内容
            using (var ms = new MemoryStream(contentLen + 6))
            {
                ms.WriteByte(0x02);
                WriteDerLength(ms, contentLen);
                if (needLeadingZero) ms.WriteByte(0x00);
                ms.Write(unsignedBigEndian, offset, len);
                return ms.ToArray();
            }
        }

        /// <summary>将字节内容编码为未使用位为 0 的 ASN.1 DER BIT STRING</summary>
        private static byte[] DerBitString(byte[] content)
        {
            // 1. 依次写入 Tag(0x03)、内容长度+1、未使用位标记 0x00 与负载字节
            using (var ms = new MemoryStream(content.Length + 7))
            {
                ms.WriteByte(0x03);
                WriteDerLength(ms, content.Length + 1);
                ms.WriteByte(0x00);
                ms.Write(content, 0, content.Length);
                return ms.ToArray();
            }
        }

        /// <summary>将多个 DER 子元素拼接封装为 ASN.1 DER SEQUENCE</summary>
        private static byte[] DerSequence(params byte[][] parts)
        {
            // 1. 汇总全部子元素总字节长度
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += parts[i].Length;

            // 2. 依次写入 Tag(0x30)、总长度与各个子元素字节
            using (var ms = new MemoryStream(total + 6))
            {
                ms.WriteByte(0x30);
                WriteDerLength(ms, total);
                for (int i = 0; i < parts.Length; i++)
                {
                    ms.Write(parts[i], 0, parts[i].Length);
                }
                return ms.ToArray();
            }
        }

        /// <summary>按 ASN.1 DER 短格式或长格式规则写入长度字节</summary>
        private static void WriteDerLength(Stream stream, int length)
        {
            // 1. 根据长度范围分别按单字节、双字节(0x81)或三字节(0x82)格式写入流
            if (length < 0x80)
            {
                stream.WriteByte((byte)length);
            }
            else if (length <= 0xFF)
            {
                stream.WriteByte(0x81);
                stream.WriteByte((byte)length);
            }
            else
            {
                stream.WriteByte(0x82);
                stream.WriteByte((byte)((length >> 8) & 0xFF));
                stream.WriteByte((byte)(length & 0xFF));
            }
        }
    }
}
