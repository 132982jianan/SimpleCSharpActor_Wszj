using System.Text.Json.Serialization;

namespace Insight.Modules.Cluster.Model;

/// <summary>全服跑马灯广播请求</summary>
public sealed class OpsMarqueeRequest
{
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    [JsonPropertyName("priority")] public int Priority { get; set; } = 1;
}
