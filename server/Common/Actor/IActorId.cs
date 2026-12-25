namespace Common.Actor;

/// <summary>Actor 唯一标识接口（实现类通常为不可变 readonly record struct 或 sealed record）</summary>
public interface IActorId
{
    /// <summary>返回该类 Actor 的类型名（用于日志、调用源与启动期校验）</summary>
    static abstract string ActorTypeName { get; }
}
