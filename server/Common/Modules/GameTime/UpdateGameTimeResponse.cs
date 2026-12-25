using System.Text.Json.Serialization;

namespace Common.Modules.GameTime;

/// <summary>单节点逻辑时钟同步结果</summary>
public sealed class NodeGameTimeSyncResult
{
    [JsonPropertyName("nodeKind")] public string NodeKind { get; set; } = "";
    [JsonPropertyName("nodeId")] public int NodeId { get; set; }
    [JsonPropertyName("applied")] public bool Applied { get; set; }
    [JsonPropertyName("currentOffsetMillis")] public long CurrentOffsetMillis { get; set; }
    [JsonPropertyName("currentGameTimeMillis")] public long CurrentGameTimeMillis { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}

/// <summary>Insight 逻辑时钟更新/重置统一响应（与 insight_web 字段 100% 对齐）</summary>
public class UpdateGameTimeResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("systemTimeMillis")] public long SystemTimeMillis { get; set; }
    [JsonPropertyName("gameTimeMillis")] public long GameTimeMillis { get; set; }
    [JsonPropertyName("offsetMillis")] public long OffsetMillis { get; set; }
    [JsonPropertyName("dayKey")] public string DayKey { get; set; } = "";
    [JsonPropertyName("timezone")] public string Timezone { get; set; } = "Asia/Shanghai";
    [JsonPropertyName("cleanedExpiredReplays")] public long CleanedExpiredReplays { get; set; }
    [JsonPropertyName("nodeResults")] public List<NodeGameTimeSyncResult> NodeResults { get; set; } = new();
}
