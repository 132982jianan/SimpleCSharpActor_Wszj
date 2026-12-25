namespace Common.Time;

/// <summary>分布式逻辑时钟变动监听器（当运维调时或跨天时回调）</summary>
public interface IGameTimeListener
{
    Task OnGameTimeChangedAsync(long newOffsetMillis, long newGameTimeMillis, bool isReset);
}
