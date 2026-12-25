using System.Text.Json.Serialization;

namespace Portal.Modules.Game.Model;

/// <summary>GET /servers 多区服列表响应</summary>
public sealed class ServerListResponse
{
    [JsonPropertyName("servers")] public List<ServerSectorEntry> Servers { get; set; } = new();
    [JsonPropertyName("crossReady")] public bool CrossReady { get; set; }
}
