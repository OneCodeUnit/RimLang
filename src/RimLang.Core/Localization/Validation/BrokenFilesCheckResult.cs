namespace RimLang.Core.Localization.Validation
{
    public class BrokenFilesCheckResult
    {
        public int CheckedFilesCount { get; set; }

        public List<BrokenFileInfo> BrokenFiles { get; set; } = [];

        public string Message
        {
            get
            {
                if (BrokenFiles.Count == 0)
                {
                    return $"Проверка завершена. Проверено файлов: {CheckedFilesCount}. Ошибок не найдено.";
                }

                return $"Проверка завершена. Проверено файлов: {CheckedFilesCount}. Найдено сломанных файлов: {BrokenFiles.Count}.";
            }
        }
    }
}