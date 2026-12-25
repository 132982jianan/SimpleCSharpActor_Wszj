using System;
using System.Collections.Generic;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using SimpleRustActor.AOT.Network;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;

namespace SimpleRustActor.HotUpdate.Net
{
    /*
     功能：纯网络通信与强类型协议路由中心，支持直连跨服无感重连（SuppressDisconnectDuringTransfer）。
     */
    public static class NetClient
    {
        private struct HandlerEntry
        {
            public Type MessageType;
            public Action<object> Dispatch;
        }

        private static readonly Dictionary<MsgId, HandlerEntry> Handlers = new Dictionary<MsgId, HandlerEntry>();
        private static bool _connected;
        private static bool _transferring;
        private static float _heartbeatTimer;

        public static bool IsConnected
        {
            get { return _connected && WebSocketManager.Instance != null && WebSocketManager.Instance.IsReady; }
        }

        public static void Init()
        {
            ProtoCodec.Init();
            Handlers.Clear();
            _connected = false;
            _transferring = false;
            _heartbeatTimer = 0f;
        }

        public static void Tick(float deltaTime)
        {
            if (!IsConnected)
            {
                return;
            }
            _heartbeatTimer += deltaTime;
            if (_heartbeatTimer >= NetConst.HeartbeatIntervalSeconds)
            {
                _heartbeatTimer = 0f;
                Send(new HeartBeatReq { ClientTime = UIRuntimeHelper.NowUnixMs() });
            }
        }

        public static void AddMsgListener<T>(Action<T> callback) where T : class
        {
            if (callback == null)
            {
                return;
            }
            if (!ProtoMsgRegistry.TryGetMsgId<T>(out MsgId msgId))
            {
                Debug.LogError($"[NetClient] 未在 ProtoMsgRegistry 找到监听类型: {typeof(T).Name}");
                return;
            }
            Handlers[msgId] = new HandlerEntry
            {
                MessageType = typeof(T),
                Dispatch = decodedMessage => callback((T)decodedMessage),
            };
        }

        public static void Connect(string wsUrl, Action onConnected)
        {
            _connected = false;
            _heartbeatTimer = 0f;

            WebSocketManager.Instance.Connect(
                wsUrl,
                () =>
                {
                    _connected = true;
                    _transferring = false;
                    _heartbeatTimer = 0f;
                    onConnected?.Invoke();
                },
                OnRawMessage,
                reason =>
                {
                    _connected = false;
                    _heartbeatTimer = 0f;
                    if (_transferring)
                    {
                        return;
                    }
                    EventBus.Emit(EventConst.NetDisconnectedEvent, reason);
                });
        }

        /// <summary>执行跨服无感直连：屏蔽旧连接断开弹窗，切换至目标节点 WS</summary>
        public static void TransferReconnect(string targetWsUrl, Action onConnected)
        {
            _transferring = true;
            _connected = false;
            _heartbeatTimer = 0f;
            if (WebSocketManager.Instance != null)
            {
                WebSocketManager.Instance.Disconnect();
            }
            Connect(targetWsUrl, onConnected);
        }

        public static bool Send<T>(T bodyMessage) where T : class
        {
            if (!IsConnected)
            {
                ToastManager.Show("网络连接尚未就绪", ToastKindConst.Error);
                return false;
            }
            byte[] rawBytes = ProtoCodec.EncodeClientMsg(bodyMessage);
            WebSocketManager.Instance.SendBytes(rawBytes);
            return true;
        }

        public static void Disconnect()
        {
            _transferring = false;
            _connected = false;
            _heartbeatTimer = 0f;
            if (WebSocketManager.Instance != null)
            {
                WebSocketManager.Instance.Disconnect();
            }
        }

        private static void OnRawMessage(byte[] rawBytes)
        {
            if (!ProtoCodec.TryDecodeClientMsg(rawBytes, out MsgId msgId, out byte[] bodyBytes))
            {
                return;
            }
            if (!Handlers.TryGetValue(msgId, out HandlerEntry handlerEntry))
            {
                return;
            }
            try
            {
                object decoded = ProtoCodec.DecodeBody(handlerEntry.MessageType, bodyBytes);
                handlerEntry.Dispatch(decoded);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[NetClient] 处理消息 {msgId} 异常: {exception}");
            }
        }
    }
}
