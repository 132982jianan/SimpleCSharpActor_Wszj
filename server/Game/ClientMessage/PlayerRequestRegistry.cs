using Common.Di;
using Common.Log;
using Common.Service;
using Game.Modules.Account.Actor;
using Game.Modules.Player.Actor;
using Game.Modules.Session.Actor;
using Google.Protobuf;
using Proto;

namespace Game.ClientMessage;

/// <summary>
/// 客户端上行请求三阶段分发注册表：
/// - 根据泛型 TReq 类名自动推导 MsgId（如 RoleCreateReq -> MsgRoleCreateReq），消除全部 Handler 样板代码；
/// - 统一记录客户端上行协议 [RECV][accountId][roleId] 全链路日志；
/// - 启动期（OnInitAsync）遍历 enum MsgId 全部奇数请求号，强制校验零重复、零遗漏。
/// </summary>
public sealed class PlayerRequestRegistry : IService
{
    private sealed record BoundHandler(
        RequestStage Stage,
        Func<object, byte[], Task> InvokeAsync,
        string HandlerName);

    private readonly Dictionary<MsgId, BoundHandler> _handlers = new();

    public ServiceOrder Order
    {
        get
        {
            return ServiceOrder.Core;
        }
    }

    private static MsgId ResolveRequestMsgId<TReq>() where TReq : class, IMessage<TReq>, new()
    {
        var enumName = "Msg" + typeof(TReq).Name;
        if (!Enum.TryParse<MsgId>(enumName, ignoreCase: false, out var msgId))
        {
            throw new InvalidOperationException($"无法从请求类型 {typeof(TReq).Name} 自动推导 MsgId（期望枚举名: {enumName}）");
        }
        return msgId;
    }

    public void BindSession<TReq>(DiContainer diContainer, ISessionRequestHandler<TReq> sessionRequestHandler)
        where TReq : class, IMessage<TReq>, new()
    {
        var msgId = ResolveRequestMsgId<TReq>();
        diContainer.RegisterInjectable(sessionRequestHandler);
        Register(msgId, RequestStage.Session, sessionRequestHandler.GetType().Name, async (actorOwner, payloadBytes) =>
        {
            var sessionActor = (SessionActor)actorOwner;
            var accountId = sessionActor.State?.AccountId;
            var roleId = sessionActor.State?.RoleId ?? 0L;
            var requestMessage = ParseAndLogClientRecv<TReq>(accountId, roleId, msgId, payloadBytes);
            if (requestMessage is null)
            {
                return;
            }
            await sessionRequestHandler.HandleAsync(sessionActor, requestMessage);
        });
    }

    public void BindAccount<TReq>(DiContainer diContainer, IAccountRequestHandler<TReq> accountRequestHandler)
        where TReq : class, IMessage<TReq>, new()
    {
        var msgId = ResolveRequestMsgId<TReq>();
        diContainer.RegisterInjectable(accountRequestHandler);
        Register(msgId, RequestStage.Account, accountRequestHandler.GetType().Name, async (actorOwner, payloadBytes) =>
        {
            var accountActor = (AccountActor)actorOwner;
            var accountId = accountActor.Id.AccountId;
            var roleId = accountActor.State?.ActiveRoleId ?? 0L;
            var requestMessage = ParseAndLogClientRecv<TReq>(accountId, roleId, msgId, payloadBytes);
            if (requestMessage is null)
            {
                return;
            }
            await accountRequestHandler.HandleAsync(accountActor, requestMessage);
        });
    }

    public void BindPlayer<TReq>(DiContainer diContainer, IPlayerRequestHandler<TReq> playerRequestHandler)
        where TReq : class, IMessage<TReq>, new()
    {
        var msgId = ResolveRequestMsgId<TReq>();
        diContainer.RegisterInjectable(playerRequestHandler);
        Register(msgId, RequestStage.Player, playerRequestHandler.GetType().Name, async (actorOwner, payloadBytes) =>
        {
            var playerActor = (PlayerActor)actorOwner;
            var accountId = playerActor.State?.AccountId;
            var roleId = playerActor.Id.PlayerId;
            var requestMessage = ParseAndLogClientRecv<TReq>(accountId, roleId, msgId, payloadBytes);
            if (requestMessage is null)
            {
                return;
            }
            await playerRequestHandler.HandleAsync(playerActor, requestMessage);
        });
    }

    private static TReq? ParseAndLogClientRecv<TReq>(string? accountId, long roleId, MsgId msgId, byte[] payloadBytes)
        where TReq : class, IMessage<TReq>, new()
    {
        try
        {
            var requestMessage = new TReq();
            requestMessage.MergeFrom(payloadBytes);
            MsgLog.LogClientRecv(accountId, roleId, msgId, requestMessage, payloadBytes.Length);
            return requestMessage;
        }
        catch (InvalidProtocolBufferException)
        {
            MsgLog.LogClientRecvInvalid(accountId, roleId, msgId, payloadBytes.Length);
            return null;
        }
    }

    private void Register(MsgId msgId, RequestStage requestStage, string handlerName, Func<object, byte[], Task> invoker)
    {
        var msgIdValue = (int)msgId;
        if (msgIdValue <= 0 || msgIdValue % 2 == 0)
        {
            throw new InvalidOperationException($"客户端上行请求 MsgId 必须为正奇数: {msgId}({msgIdValue})");
        }
        if (!_handlers.TryAdd(msgId, new BoundHandler(requestStage, invoker, handlerName)))
        {
            throw new InvalidOperationException($"重复注册客户端上行协议处理器: {msgId} -> {handlerName}");
        }
    }

    public RequestStage? GetStage(MsgId msgId)
    {
        return _handlers.TryGetValue(msgId, out var boundHandler) ? boundHandler.Stage : null;
    }

    public async Task<bool> DispatchAsync(RequestStage expectedStage, MsgId msgId, object actorOwner, byte[] payloadBytes)
    {
        if (!_handlers.TryGetValue(msgId, out var boundHandler) || boundHandler.Stage != expectedStage)
        {
            return false;
        }
        await boundHandler.InvokeAsync(actorOwner, payloadBytes);
        return true;
    }

    public void ValidateAllOddMsgIdsRegistered()
    {
        var missingHandlers = new List<string>();
        var oddRequestCount = 0;
        foreach (var msgId in Enum.GetValues<MsgId>())
        {
            var msgIdValue = (int)msgId;
            if (msgIdValue > 0 && msgIdValue % 2 == 1)
            {
                oddRequestCount++;
                if (!_handlers.ContainsKey(msgId))
                {
                    missingHandlers.Add($"{msgId}({msgIdValue})");
                }
            }
        }

        if (missingHandlers.Count > 0)
        {
            throw new InvalidOperationException("Game 节点缺少客户端上行协议处理器: " + string.Join(", ", missingHandlers));
        }

        Serilog.Log.Information("PlayerRequestRegistry 启动强校验通过: 全部 {Count} 个奇数客户端请求协议零重复、零遗漏", oddRequestCount);
    }

    public Task OnInitAsync()
    {
        ValidateAllOddMsgIdsRegistered();
        return Task.CompletedTask;
    }
}
