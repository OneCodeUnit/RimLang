using RimLang.Core.Common;

namespace RimLang.Core.Modules.AutoTranslation;

/// <summary>
/// Управляет базой данных переводов и автоматическим переводом файлов.
/// </summary>
public interface IAutoTranslator
{
    /// <summary>Загружает и анализирует базу данных, возвращает количество тегов.</summary>
    OperationResult LoadDatabase(string databasePath);

    /// <summary>Создаёт новую пустую базу данных (удаляет существующую).</summary>
    void NewDatabase(string databasePath);

    /// <summary>Добавляет теги из XML-файла в базу данных.</summary>
    OperationResult CreateDatabase(string databasePath, string currentFile, string collectionName, bool rewrite);

    /// <summary>Переводит теги в XML-файле, используя базу данных.</summary>
    OperationResult TranslateFile(string databasePath, string currentFile, string collectionName);
}
