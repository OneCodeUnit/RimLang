namespace RimLang.Core.Localization.Models
{
    public class LanguageObject
    {
        public string Key { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;

        public string? Comment { get; set; }
    }
}