using System.Text.Json.Serialization;

namespace RimLang.Core.Models.Morpher;

public class PluralForms
{
    [JsonPropertyName("И")]
    public string? Nominative { get; set; }
}
