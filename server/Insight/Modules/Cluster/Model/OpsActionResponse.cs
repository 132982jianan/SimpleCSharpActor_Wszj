using System.Text.Json.Serialization;

namespace Insight.Modules.Cluster.Model;

/// <summary>运维操作通用响应</summary>
public sealed class OpsActionResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("deliveredCount")] public int DeliveredCount { get; set; }
}
