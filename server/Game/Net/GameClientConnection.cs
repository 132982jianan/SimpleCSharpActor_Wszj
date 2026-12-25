using System.Net.WebSockets;
using System.Threading.Channels;
using Common.Net;
using Common.Proto;
using Proto;
using Serilog;

namespace Game.Net;

/// <summary>
/// 单个客户端 WebSocket 加密长连接会话包装器：
/// - 读超时 30s、写超时 20s（与 SimpleRustActor/Netty 100% 对齐）；
/// - 独立写循环从无界 Channel 串行加密发帧，避免 WebSocket.SendAsync 并发异常。
/// </summary>
public sealed class GameClientConnection
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(20);

    private readonly WebSocket _webSocket;
    private readonly CryptSession _crypt = new();
    private readonly Channel<byte[]> _outboundChannel = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });
    private readonly CancellationTokenSource _closeCts = new();
    private int _closed;

    public long SessionId { get; }

    public GameClientConnection(long sessionId, WebSocket webSocket)
    {
        SessionId = sessionId;
        _webSocket = webSocket;
    }

    /// <summary>向客户端加密发送业务下行包（由 SessionActor 邮箱安全调用）</summary>
    public bool EnqueueSend(MsgId msgId, byte[] payloadBytes)
    {
        if (Volatile.Read(ref _closed) != 0 || !_crypt.IsHandshakeDone) return false;
        try
        {
            var plainPacket = ClientMessageRegistry.EncodeClientPacket(msgId, payloadBytes);
            var encryptedFrame = _crypt.EncodeFrame(plainPacket);
            return _outboundChannel.Writer.TryWrite(encryptedFrame);
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "加密下行消息失败: sid={Sid}, msgId={MsgId}", SessionId, msgId);
            return false;
        }
    }

    /// <summary>主动关闭连接（等待已排队消息发完或直接关闭）</summary>
    public void RequestClose()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        _outboundChannel.Writer.TryComplete();
        _closeCts.CancelAfter(TimeSpan.FromMilliseconds(300));
    }

    /// <summary>驱动当前 WebSocket 的握手、收包与写循环生命周期</summary>
    public async Task RunAsync(
        Action<GameClientConnection> onHandshakeCompleted,
        Action<MsgId, byte[]> onClientMessage,
        Action<string> onDisconnected,
        CancellationToken serverShutdownToken)
    {
        using var linkedCancellationSource = CancellationTokenSource.CreateLinkedTokenSource(_closeCts.Token, serverShutdownToken);
        var writerTask = Task.Run(() => WriteLoopAsync(linkedCancellationSource.Token));
        var handshakeNotified = false;
        var disconnectReason = "连接已关闭";

        try
        {
            var receiveBuffer = new byte[16 * 1024];
            while (_webSocket.State == WebSocketState.Open && !linkedCancellationSource.IsCancellationRequested)
            {
                using var readCancellationSource = CancellationTokenSource.CreateLinkedTokenSource(linkedCancellationSource.Token);
                readCancellationSource.CancelAfter(ReadTimeout);

                using var frameStream = new MemoryStream();
                WebSocketReceiveResult receiveResult;
                do
                {
                    receiveResult = await _webSocket.ReceiveAsync(receiveBuffer, readCancellationSource.Token);
                    if (receiveResult.MessageType == WebSocketMessageType.Close)
                    {
                        disconnectReason = "客户端主动关闭连接";
                        goto ExitLoop;
                    }
                    if (receiveResult.Count > 0)
                    {
                        frameStream.Write(receiveBuffer, 0, receiveResult.Count);
                    }
                } while (!receiveResult.EndOfMessage);

                if (receiveResult.MessageType != WebSocketMessageType.Binary || frameStream.Length == 0)
                {
                    continue;
                }

                var rawChunk = frameStream.ToArray();
                var (handshakeReply, decryptedPayloads) = _crypt.FeedChunk(rawChunk);

                if (handshakeReply is not null)
                {
                    _outboundChannel.Writer.TryWrite(handshakeReply);
                    if (!handshakeNotified)
                    {
                        handshakeNotified = true;
                        onHandshakeCompleted(this);
                    }
                }

                foreach (var plainPayload in decryptedPayloads)
                {
                    var clientMessage = ClientMsg.Parser.ParseFrom(plainPayload);
                    onClientMessage(clientMessage.MsgId, clientMessage.Body.ToByteArray());
                }
            }
        ExitLoop:;
        }
        catch (OperationCanceledException)
        {
            disconnectReason = Volatile.Read(ref _closed) != 0 ? "服务端主动关闭" : "读取超时或停服";
        }
        catch (WebSocketException webSocketException)
        {
            disconnectReason = $"WebSocket 断开: {webSocketException.Message}";
        }
        catch (Exception exception)
        {
            disconnectReason = $"连接异常: {exception.Message}";
            Serilog.Log.Warning(exception, "GameClientConnection 异常: sid={Sid}", SessionId);
        }
        finally
        {
            Interlocked.Exchange(ref _closed, 1);
            _outboundChannel.Writer.TryComplete();
            try { await writerTask; } catch { }

            if (_webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    using var closeTimeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, disconnectReason, closeTimeoutSource.Token);
                }
                catch { }
            }

            if (handshakeNotified)
            {
                onDisconnected(disconnectReason);
            }
        }
    }

    private async Task WriteLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var encryptedFrame in _outboundChannel.Reader.ReadAllAsync(cancellationToken))
            {
                if (_webSocket.State != WebSocketState.Open) break;
                using var writeCancellationSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                writeCancellationSource.CancelAfter(WriteTimeout);
                await _webSocket.SendAsync(encryptedFrame, WebSocketMessageType.Binary, true, writeCancellationSource.Token);
            }
        }
        catch
        {
            // 连接断开或写超时，由读循环统一收尾
        }
    }
}
