namespace Common.Modules.Id;

/// <summary>零 DB 往返 64 位内存发号器（[10bit group | 41bit ts | 12bit seq]，用于会话 ID 与房聊消息 ID）</summary>
public sealed class IdGroup
{
    private const long EpochMillis = 1_700_000_000_000L;
    private readonly long _groupId;
    private long _lastState;

    public IdGroup(int groupId)
    {
        _groupId = (groupId & 0x3FFL) << 53;
    }

    public long NextId()
    {
        while (true)
        {
            var previousState = Volatile.Read(ref _lastState);
            var previousTimestamp = previousState >> 12;
            var previousSequence = previousState & 0xFFFL;
            var currentTimestamp = Math.Max(1L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - EpochMillis);

            long nextTimestamp;
            long nextSequence;
            if (currentTimestamp > previousTimestamp)
            {
                nextTimestamp = currentTimestamp;
                nextSequence = 0;
            }
            else if (previousSequence < 0xFFFL)
            {
                nextTimestamp = previousTimestamp;
                nextSequence = previousSequence + 1;
            }
            else
            {
                nextTimestamp = previousTimestamp + 1;
                nextSequence = 0;
            }

            var nextState = (nextTimestamp << 12) | nextSequence;
            if (Interlocked.CompareExchange(ref _lastState, nextState, previousState) == previousState)
            {
                return _groupId | nextState;
            }
        }
    }
}
