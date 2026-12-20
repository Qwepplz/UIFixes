using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace UIFixes.Server;

public record Location
{
    [JsonPropertyName("parentId")]
    public string ParentId { get; set; }

    [JsonPropertyName("slotId")]
    public string SlotId { get; set; }

    [JsonPropertyName("position")]
    public ItemLocation Position { get; set; }
}