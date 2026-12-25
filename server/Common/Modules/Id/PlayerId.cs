namespace Common.Modules.Id;

/// <summary>玩家 ID 分区编码器（与 SimpleRustActor / SimpleKtActor 公式 100% 一致）</summary>
public readonly record struct PlayerId(long Raw)
{
    public const long Header = 10_123_456_789L;
    public const long RobotMax = 26_000L;
    public const int SeqBits = 28;
    public const long SeqMask = (1L << SeqBits) - 1L;

    public static PlayerId GenPlayerId(long sequenceValue, int areaCode)
    {
        if (areaCode < 0 || sequenceValue < 1 || sequenceValue > (SeqMask - RobotMax))
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceValue), $"PlayerId 参数越界: seq={sequenceValue}, area={areaCode}");
        }
        var encodedPlayerId = Header + ((long)areaCode << SeqBits) + RobotMax + sequenceValue;
        return new PlayerId(encodedPlayerId);
    }
}
