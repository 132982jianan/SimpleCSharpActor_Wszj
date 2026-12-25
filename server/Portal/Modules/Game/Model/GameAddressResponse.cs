using System.Text.Json.Serialization;

namespace Portal.Modules.Game.Model;

/// <summary>Portal 返回给客户端直连的 Game 公网地址（集群未就绪时省略两个字段）</summary>
public sealed class GameAddressResponse
{
    [JsonPropertyName("ip")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Ip { get; set; }

    [JsonPropertyName("port")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Port { get; set; }
}
