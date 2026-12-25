using System.Text.Json.Serialization;

namespace Portal.Modules.Game.Model;

/// <summary>单个普通区服入口信息</summary>
public sealed class ServerSectorEntry
{
    [JsonPropertyName("sectorId")] public int SectorId { get; set; }
    [JsonPropertyName("sectorName")] public string SectorName { get; set; } = string.Empty;
    [JsonPropertyName("ip")] public string Ip { get; set; } = string.Empty;
    [JsonPropertyName("port")] public int Port { get; set; }
    [JsonPropertyName("wsUrl")] public string WsUrl { get; set; } = string.Empty;
    [JsonPropertyName("status")] public int Status { get; set; } = 1;
}
