using Common.Actor;

namespace Common.Service;

/// <summary>Actor 消息绑定器接口（集中向 ActorManager 注册某组 Actor 的全部 Ask/Answer 处理器）</summary>
public interface IActorHandler
{
    void RegisterHandlers(ActorManager actorManager);
}
