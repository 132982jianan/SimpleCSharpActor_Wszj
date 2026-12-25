using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using Common.Net;
using Google.Protobuf;
using Proto;

namespace Robot;

/// <summary>独立加密 WebSocket MMO 测试客户端（RSA-1024 + AES-128-ECB/PKCS7 + varint32 + Protobuf + 自动直连切服）</summary>
public sealed class EncryptedWsClient : IAsyncDisposable
{
    private ClientWebSocket _clientWebSocket = new();
    private readonly List<byte> _receiveBuffer = new();
    private Channel<(MsgId MsgId, byte[] Body)> _incomingMessages = Channel.CreateUnbounded<(MsgId, byte[])>();
    private readonly List<(MsgId MsgId, byte[] Body)> _pendingMessages = new();
    private CancellationTokenSource _cancellationTokenSource = new();
    private byte[]? _aesKey;
    private Task? _receiveLoopTask;
    private bool _disposed;

    public string CurrentWsUrl { get; private set; } = string.Empty;

    public async Task ConnectAsync(string webSocketUrl)
    {
        CurrentWsUrl = webSocketUrl;
        await _clientWebSocket.ConnectAsync(new Uri(webSocketUrl), _cancellationTokenSource.Token);

        // 1. 生成 RSA-1024 密钥对并发送 X.509 SPKI DER 公钥
        using var rsaProvider = RSA.Create(1024);
        var publicKeySpkiBytes = rsaProvider.ExportSubjectPublicKeyInfo();
        var publicKeyFrame = Varint32Codec.PrependVarint32(publicKeySpkiBytes);
        await _clientWebSocket.SendAsync(publicKeyFrame, WebSocketMessageType.Binary, true, _cancellationTokenSource.Token);

        // 2. 等待服务端回写 RSA 加密的 16 字节 AES-128 密钥
        var receiveBuffer = new byte[16 * 1024];
        while (_aesKey is null)
        {
            var receivedChunk = await ReceiveBinaryMessageAsync(receiveBuffer, _cancellationTokenSource.Token);
            if (receivedChunk is null)
            {
                throw new IOException("握手期间连接关闭");
            }
            _receiveBuffer.AddRange(receivedChunk);
            if (TryPopFrame(out var encryptedKeyFrame))
            {
                _aesKey = rsaProvider.Decrypt(encryptedKeyFrame, RSAEncryptionPadding.Pkcs1);
            }
        }

        // 3. 启动后台收包解码循环
        _receiveLoopTask = Task.Run(() => ReceiveLoopAsync(_cancellationTokenSource.Token));
    }

    public async Task ReconnectAsync(string targetWebSocketUrl)
    {
        await CloseConnectionOnlyAsync();
        _clientWebSocket = new ClientWebSocket();
        _receiveBuffer.Clear();
        _pendingMessages.Clear();
        _incomingMessages = Channel.CreateUnbounded<(MsgId, byte[])>();
        _cancellationTokenSource = new CancellationTokenSource();
        _aesKey = null;
        _receiveLoopTask = null;
        await ConnectAsync(targetWebSocketUrl);
    }

    public async Task SendAsync(MsgId msgId, IMessage payload)
    {
        if (_aesKey is null)
        {
            throw new InvalidOperationException("尚未完成加密握手");
        }
        var clientMessage = new ClientMsg
        {
            MsgId = msgId,
            Body = ByteString.CopyFrom(payload.ToByteArray())
        };
        var plainBytes = clientMessage.ToByteArray();
        using var aesAlgorithm = Aes.Create();
        aesAlgorithm.Key = _aesKey;
        var cipherBytes = aesAlgorithm.EncryptEcb(plainBytes, PaddingMode.PKCS7);
        var encodedFrame = Varint32Codec.PrependVarint32(cipherBytes);
        await _clientWebSocket.SendAsync(encodedFrame, WebSocketMessageType.Binary, true, _cancellationTokenSource.Token);
    }

    /// <summary>等待指定 MsgId 的响应或推送（默认 10s 超时），其它乱序到达的推送会暂存不丢弃</summary>
    public async Task<T> ExpectAsync<T>(MsgId expectedMsgId, MessageParser<T> messageParser, int timeoutSeconds = 10)
        where T : IMessage<T>
    {
        for (var pendingIndex = 0; pendingIndex < _pendingMessages.Count; pendingIndex++)
        {
            if (_pendingMessages[pendingIndex].MsgId == expectedMsgId)
            {
                var matchedMessage = _pendingMessages[pendingIndex];
                _pendingMessages.RemoveAt(pendingIndex);
                return messageParser.ParseFrom(matchedMessage.Body);
            }
        }

        using var timeoutCancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        while (await _incomingMessages.Reader.WaitToReadAsync(timeoutCancellationTokenSource.Token))
        {
            while (_incomingMessages.Reader.TryRead(out var incomingMessage))
            {
                if (incomingMessage.MsgId == expectedMsgId)
                {
                    return messageParser.ParseFrom(incomingMessage.Body);
                }
                _pendingMessages.Add(incomingMessage);
            }
        }
        throw new TimeoutException($"等待消息 {expectedMsgId} 超时");
    }

    /// <summary>清空当前待消费缓存队列</summary>
    public void DrainPending()
    {
        _pendingMessages.Clear();
        while (_incomingMessages.Reader.TryRead(out _))
        {
        }
    }

    /// <summary>账号登录 + 自动创角（若无角色）+ 选角进入游戏</summary>
    public async Task<(AccountLoginResp AccountResp, PlayerLoginResp LoginResp, PlayerLoginFinishPush FinishPush)> LoginAndEnterRoleAsync(
        string loginName,
        string roleName,
        int profession = 1)
    {
        await SendAsync(MsgId.MsgAccountLoginReq, new AccountLoginReq
        {
            LoginType = LoginType.LoginDebug,
            LoginName = loginName
        });
        var accountResp = await ExpectAsync(MsgId.MsgAccountLoginResp, AccountLoginResp.Parser);
        if (accountResp.Code != ErrorCode.ErrOk)
        {
            throw new Exception($"账号登录失败: {accountResp.Code}");
        }

        long chosenRoleId;
        if (accountResp.Roles.Count == 0)
        {
            await SendAsync(MsgId.MsgRoleCreateReq, new RoleCreateReq
            {
                Name = roleName,
                Profession = profession
            });
            var createResp = await ExpectAsync(MsgId.MsgRoleCreateResp, RoleCreateResp.Parser);
            if (createResp.Code != ErrorCode.ErrOk)
            {
                throw new Exception($"创角失败: {createResp.Code}");
            }
            chosenRoleId = createResp.Role.RoleId;
        }
        else
        {
            chosenRoleId = accountResp.Roles[0].RoleId;
        }

        await SendAsync(MsgId.MsgPlayerLoginReq, new PlayerLoginReq { RoleId = chosenRoleId });
        var loginResp = await ExpectAsync(MsgId.MsgPlayerLoginResp, PlayerLoginResp.Parser);
        var finishPush = await ExpectAsync(MsgId.MsgPlayerLoginFinishPush, PlayerLoginFinishPush.Parser);
        return (accountResp, loginResp, finishPush);
    }

    /// <summary>响应服务端 CrossTransferPush：断开旧服 WS，直连目标服 WS，发送 TransferLoginReq 并进图</summary>
    public async Task<(TransferLoginResp TransferResp, MapEnterResp EnterResp)> ExecuteCrossTransferAsync(
        CrossTransferPush transferPush,
        Func<string, string>? wsUrlRewriter = null)
    {
        var targetUrl = wsUrlRewriter is not null ? wsUrlRewriter(transferPush.TargetWsUrl) : transferPush.TargetWsUrl;
        await ReconnectAsync(targetUrl);

        await SendAsync(MsgId.MsgTransferLoginReq, new TransferLoginReq
        {
            TransferToken = transferPush.TransferToken,
            RoleId = transferPush.RoleId
        });
        var transferResp = await ExpectAsync(MsgId.MsgTransferLoginResp, TransferLoginResp.Parser);
        _ = await ExpectAsync(MsgId.MsgPlayerLoginFinishPush, PlayerLoginFinishPush.Parser);

        await SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
        var enterResp = await ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
        return (transferResp, enterResp);
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var receiveBuffer = new byte[16 * 1024];
        try
        {
            while (!cancellationToken.IsCancellationRequested && _clientWebSocket.State == WebSocketState.Open)
            {
                var receivedChunk = await ReceiveBinaryMessageAsync(receiveBuffer, cancellationToken);
                if (receivedChunk is null)
                {
                    break;
                }
                _receiveBuffer.AddRange(receivedChunk);
                while (TryPopFrame(out var cipherFrame))
                {
                    using var aesAlgorithm = Aes.Create();
                    aesAlgorithm.Key = _aesKey!;
                    var plainBytes = aesAlgorithm.DecryptEcb(cipherFrame, PaddingMode.PKCS7);
                    var clientMessage = ClientMsg.Parser.ParseFrom(plainBytes);
                    _incomingMessages.Writer.TryWrite((clientMessage.MsgId, clientMessage.Body.ToByteArray()));
                }
            }
        }
        catch
        {
            // ignore disconnect
        }
        finally
        {
            _incomingMessages.Writer.TryComplete();
        }
    }

    private bool TryPopFrame(out byte[] frameBytes)
    {
        var bufferSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_receiveBuffer);
        if (Varint32Codec.TryReadFrame(bufferSpan, 1024 * 1024, out frameBytes, out var consumedBytes))
        {
            _receiveBuffer.RemoveRange(0, consumedBytes);
            return true;
        }
        return false;
    }

    private async Task<byte[]?> ReceiveBinaryMessageAsync(byte[] receiveBuffer, CancellationToken cancellationToken)
    {
        using var memoryStream = new MemoryStream();
        while (true)
        {
            var receiveResult = await _clientWebSocket.ReceiveAsync(receiveBuffer, cancellationToken);
            if (receiveResult.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }
            if (receiveResult.Count > 0)
            {
                memoryStream.Write(receiveBuffer, 0, receiveResult.Count);
            }
            if (receiveResult.EndOfMessage)
            {
                return memoryStream.ToArray();
            }
        }
    }

    private async Task CloseConnectionOnlyAsync()
    {
        _cancellationTokenSource.Cancel();
        if (_clientWebSocket.State == WebSocketState.Open)
        {
            try
            {
                using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _clientWebSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "transfer or close", closeCts.Token);
            }
            catch
            {
            }
        }
        if (_receiveLoopTask is not null)
        {
            try
            {
                await _receiveLoopTask;
            }
            catch
            {
            }
        }
        _clientWebSocket.Dispose();
        _cancellationTokenSource.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        await CloseConnectionOnlyAsync();
    }
}
