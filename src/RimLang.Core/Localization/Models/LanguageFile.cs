namespace RimLang.Core.Localization.Models
{
    public class LanguageFile
    {
        public string FilePath { get; set; } = string.Empty;
        public List<LanguageObject> Entries { get; set; } = [];
    }
}