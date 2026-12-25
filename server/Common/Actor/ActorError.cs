namespace Common.Actor;

/// <summary>Actor 调度与执行错误枚举</summary>
public enum ActorErrorKind
{
    NotFound,
    AlreadyExists,
    HandlerNotFound,
    InitialStateNotAllowed,
    ShuttingDown,
    SelfCallDeadlock,
    HandlerFailed
}

/// <summary>Actor 内部调度异常（CallProtoAsync 中 NotFound / AlreadyExists / ShuttingDown 统一收敛返回 default）</summary>
public sealed class ActorException : Exception
{
    public ActorErrorKind Kind { get; }

    public ActorException(ActorErrorKind errorKind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = errorKind;
    }
}
