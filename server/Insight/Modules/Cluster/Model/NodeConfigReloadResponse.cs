using System.Text.Json.Serialization;

namespace Insight.Modules.Cluster.Model;

/// <summary>单节点配置热重载结果</summary>
public sealed class NodeConfigReloadResponse
{
    [JsonPropertyName("nodeKind")] public string NodeKind { get; set; } = "";
    [JsonPropertyName("nodeId")] public int NodeId { get; set; }
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}
