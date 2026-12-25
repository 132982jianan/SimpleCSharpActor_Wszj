using Game.Modules.Account.Actor;
using Game.Modules.Player.Actor;
using Game.Modules.Session.Actor;
using Google.Protobuf;

namespace Game.ClientMessage;

/// <summary>客户端请求所属会话阶段</summary>
public enum RequestStage
{
    Session,
    Account,
    Player
}

/// <summary>会话阶段客户端上行请求处理器接口（MsgId 由泛型 TReq 自动推导）</summary>
public interface ISessionRequestHandler<in TReq> where TReq : class, IMessage<TReq>, new()
{
    Task HandleAsync(SessionActor sessionActor, TReq request);
}

/// <summary>账号选服阶段客户端上行请求处理器接口（MsgId 由泛型 TReq 自动推导）</summary>
public interface IAccountRequestHandler<in TReq> where TReq : class, IMessage<TReq>, new()
{
    Task HandleAsync(AccountActor accountActor, TReq request);
}

/// <summary>角色逻辑阶段客户端上行请求处理器接口（MsgId 由泛型 TReq 自动推导）</summary>
public interface IPlayerRequestHandler<in TReq> where TReq : class, IMessage<TReq>, new()
{
    Task HandleAsync(PlayerActor playerActor, TReq request);
}
