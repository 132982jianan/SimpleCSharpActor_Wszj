using System.Text.Json.Serialization;

namespace Insight.Modules.GameTime.Model;

/// <summary>Insight 调整逻辑时钟请求（operation: SET | ADD_HOURS | NEXT_DAY | NEXT_WEEK | RESET）</summary>
public sealed class UpdateGameTimeRequest
{
    [JsonPropertyName("operation")] public string Operation { get; set; } = "";
    [JsonPropertyName("targetTimeMillis")] public long? TargetTimeMillis { get; set; }
    [JsonPropertyName("deltaHours")] public long? DeltaHours { get; set; }
}
