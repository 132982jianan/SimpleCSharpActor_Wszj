namespace Common.Actor;

/// <summary>Actor 独占可变状态标记接口（仅允许在所属 Actor 邮箱任务循环内读写，严禁外部并发访问）</summary>
public interface IActorState
{
}
