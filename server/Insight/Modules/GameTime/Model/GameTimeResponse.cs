using System.Text.Json.Serialization;

namespace Insight.Modules.GameTime.Model;

/// <summary>Insight 查询当前逻辑时钟响应</summary>
public sealed class GameTimeResponse
{
    [JsonPropertyName("systemTimeMillis")] public long SystemTimeMillis { get; set; }
    [JsonPropertyName("gameTimeMillis")] public long GameTimeMillis { get; set; }
    [JsonPropertyName("offsetMillis")] public long OffsetMillis { get; set; }
    [JsonPropertyName("dayKey")] public string DayKey { get; set; } = "";
    [JsonPropertyName("timezone")] public string Timezone { get; set; } = "Asia/Shanghai";
}
