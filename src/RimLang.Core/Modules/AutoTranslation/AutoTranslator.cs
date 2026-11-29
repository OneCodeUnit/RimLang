using RimLang.Core.Common;
using RimLang.Core.Parsers;
using RimLang.Core.Repositories;

namespace RimLang.Core.Modules.AutoTranslation;

/// <summary>
/// Фасад над TranslationRepository и TranslationParser.
/// Реализует IAutoTranslator.
/// </summary>
public class AutoTranslator : IAutoTranslator
{
    public OperationResult LoadDatabase(string databasePath)
    {
        var repository = new TranslationRepository(databasePath);
        return repository.Analyze("translated_tags");
    }

    public void NewDatabase(string databasePath)
    {
        if (File.Exists(databasePath))
            File.Delete(databasePath);
        // Создание нового файла БД происходит при первом обращении через LiteDB
        _ = new TranslationRepository(databasePath);
    }

    public OperationResult CreateDatabase(string databasePath, string currentFile, string collectionName, bool rewrite)
    {
        var repository = new TranslationRepository(databasePath);
        return TranslationParser.ParseAndSaveToDatabase(currentFile, repository, collectionName, rewrite);
    }

    public OperationResult TranslateFile(string databasePath, string currentFile, string collectionName)
    {
        var repository = new TranslationRepository(databasePath);
        return TranslationParser.ParseAndTranslateTags(currentFile, repository, collectionName);
    }
}
