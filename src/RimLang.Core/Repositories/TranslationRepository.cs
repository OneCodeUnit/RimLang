using LiteDB;
using RimLang.Core.Common;
using RimLang.Core.Models;

namespace RimLang.Core.Repositories;

/// <summary>
/// Хранилище тегов перевода на базе LiteDB.
/// </summary>
public class TranslationRepository
{
    private readonly string _databasePath;

    public TranslationRepository(string databasePath)
    {
        _databasePath = databasePath;
    }

    public TranslationRepository()
    {
        _databasePath = "RimLang.db";
    }

    public void SaveTags(List<RimTag> tags, string collectionName, bool rewrite)
    {
        using var db = new LiteDatabase(_databasePath);
        var collection = db.GetCollection<RimTag>(collectionName);
        foreach (var tag in tags)
        {
            if (rewrite)
                collection.Upsert(tag);
            else if (!collection.Exists(x => x.TagDef == tag.TagDef && x.TagType == tag.TagType))
                collection.Insert(tag);
        }
    }

    public string GetTag(RimTag tag, string collectionName)
    {
        using var db = new LiteDatabase(_databasePath);
        var collection = db.GetCollection<RimTag>(collectionName);
        var result = collection.FindOne(x => x.TagType == tag.TagType && x.TagComment == tag.TagText);
        return result?.TagText ?? string.Empty;
    }

    public OperationResult Analyze(string collectionName)
    {
        using var db = new LiteDatabase(_databasePath);
        var collection = db.GetCollection<RimTag>(collectionName);
        int count = collection.Count();
        return count > 0
            ? OperationResult.Ok($"{count} тегов.")
            : OperationResult.Fail("ничего нет или произошла ошибка");
    }

    public OperationResult Clear(string collectionName)
    {
        using var db = new LiteDatabase(_databasePath);
        var collection = db.GetCollection<RimTag>(collectionName);
        int result = collection.DeleteAll();
        return OperationResult.Ok($"Удалено {result} записей.");
    }
}
