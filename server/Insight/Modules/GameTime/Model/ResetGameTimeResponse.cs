using Common.Modules.GameTime;

namespace Insight.Modules.GameTime.Model;

/// <summary>POST /api/game-time/reset 重置逻辑时钟响应模型（与 UpdateGameTimeResponse JSON 契约一致）</summary>
public sealed class ResetGameTimeResponse : UpdateGameTimeResponse
{
    public static ResetGameTimeResponse From(UpdateGameTimeResponse updateGameTimeResponse)
    {
        return new ResetGameTimeResponse
        {
            Ok = updateGameTimeResponse.Ok,
            Message = updateGameTimeResponse.Message,
            SystemTimeMillis = updateGameTimeResponse.SystemTimeMillis,
            GameTimeMillis = updateGameTimeResponse.GameTimeMillis,
            OffsetMillis = updateGameTimeResponse.OffsetMillis,
            DayKey = updateGameTimeResponse.DayKey,
            Timezone = updateGameTimeResponse.Timezone,
            CleanedExpiredReplays = updateGameTimeResponse.CleanedExpiredReplays,
            NodeResults = updateGameTimeResponse.NodeResults
        };
    }
}
