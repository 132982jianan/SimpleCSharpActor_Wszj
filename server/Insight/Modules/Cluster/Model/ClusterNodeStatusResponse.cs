using System.Text.Json.Serialization;

namespace Insight.Modules.Cluster.Model;

/// <summary>Insight 展示的单个集群节点实时巡检状态（含 normal/cross、在线人数与活跃地图数）</summary>
public sealed class ClusterNodeStatusResponse
{
    [JsonPropertyName("nodeKind")] public string NodeKind { get; set; } = string.Empty;
    [JsonPropertyName("nodeId")] public int NodeId { get; set; }
    [JsonPropertyName("serverType")] public string ServerType { get; set; } = "normal";
    [JsonPropertyName("processName")] public string ProcessName { get; set; } = string.Empty;
    [JsonPropertyName("privateIp")] public string PrivateIp { get; set; } = string.Empty;
    [JsonPropertyName("privateRpcPort")] public int PrivateRpcPort { get; set; }
    [JsonPropertyName("publicIp")] public string PublicIp { get; set; } = string.Empty;
    [JsonPropertyName("publicPort")] public int PublicPort { get; set; }
    [JsonPropertyName("reachable")] public bool Reachable { get; set; }
    [JsonPropertyName("startInstant")] public long StartInstant { get; set; }
    [JsonPropertyName("systemTimeMillis")] public long SystemTimeMillis { get; set; }
    [JsonPropertyName("gameTimeMillis")] public long GameTimeMillis { get; set; }
    [JsonPropertyName("offsetMillis")] public long OffsetMillis { get; set; }
    [JsonPropertyName("usedMemoryMb")] public long UsedMemoryMb { get; set; }
    [JsonPropertyName("maxMemoryMb")] public long MaxMemoryMb { get; set; }
    [JsonPropertyName("availableProcessors")] public int AvailableProcessors { get; set; }
    [JsonPropertyName("onlinePlayers")] public int OnlinePlayers { get; set; }
    [JsonPropertyName("activeMaps")] public int ActiveMaps { get; set; }
    [JsonPropertyName("error")] public string Error { get; set; } = string.Empty;
}
