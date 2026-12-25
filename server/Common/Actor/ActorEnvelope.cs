using Google.Protobuf;

namespace Common.Actor;

/// <summary>投递至 Actor 邮箱的单条消息信封（附带全链路调用源快照）</summary>
internal sealed class ActorEnvelope
{
    public required Type AskType { get; init; }
    public required string AskName { get; init; }
    public required IMessage Payload { get; init; }
    public required bool Spawning { get; init; }
    public required string CallerOrigin { get; init; }
    public string? RpcServicePrefix { get; init; }
    public TaskCompletionSource<IMessage>? ReplyCompletionSource { get; init; }
}
