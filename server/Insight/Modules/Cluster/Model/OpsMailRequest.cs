using System.Text.Json.Serialization;

namespace Insight.Modules.Cluster.Model;

/// <summary>全服或单人运维邮件发送请求</summary>
public sealed class OpsMailRequest
{
    [JsonPropertyName("sectorId")] public int SectorId { get; set; }
    [JsonPropertyName("targetRoleId")] public long TargetRoleId { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    [JsonPropertyName("attachmentsSpec")] public string AttachmentsSpec { get; set; } = string.Empty;
}
