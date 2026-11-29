using System.Collections.Generic;
using System.Linq;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Описание инструмента для списка в левой части окна.
/// </summary>
/// <param name="Id">Постоянный идентификатор: по нему запоминается последний выбранный инструмент.</param>
/// <param name="Group">Группа, в которой инструмент показывается в списке.</param>
/// <param name="Title">Короткое название в списке.</param>
/// <param name="Description">Одна-две фразы о том, что делает инструмент.</param>
public sealed record ToolInfo(string Id, string Group, string Title, string Description);

/// <summary>
/// Список инструментов ModKit в том порядке, в котором они показываются в окне.
/// </summary>
public static class ToolCatalog
{
    public const string CheckGroup = "Проверка и исправление";
    public const string PrepareGroup = "Подготовка перевода";
    public const string CompareGroup = "Сравнение версий";

    public static IReadOnlyList<ToolInfo> All { get; } =
    [
        new("structure", CheckGroup, "Проверка структуры",
            "Находит файлы, которые игра не сможет прочитать: битый XML, нет корня LanguageData, "
            + "пустой файл, неверная декларация. Файлы не изменяются."),
        new("encoding", CheckGroup, "Исправление кодировки",
            "Приводит файлы к одному виду: UTF-8 с BOM, переносы строк CRLF, "
            + "табуляция заменяется двумя пробелами."),
        new("rename", CheckGroup, "Переименование файлов",
            "Добавляет к имени файла название модуля, чтобы одинаковые имена из Common, 1.5 и 1.6 "
            + "не путались: Damages.xml → Damages_Common.xml."),
        new("comments", PrepareGroup, "Комментарии EN",
            "Перед каждым тегом добавляет строку <!-- EN: … --> с английским текстом. "
            + "Теги, у которых комментарий уже есть, пропускаются."),
        new("cases", PrepareGroup, "Склонения и роды",
            "Собирает названия из DefInjected, получает падежи через сервис Морфер "
            + "и раскладывает слова по родам в папке WordInfo."),
        new("comment-changes", CompareGroup, "Изменения в комментариях",
            "Сравнивает комментарии EN в двух версиях перевода и показывает, "
            + "где изменился английский оригинал."),
        new("same-text", CompareGroup, "Одинаковый текст",
            "Сравнивает файлы двух папок версий мода: какие совпадают полностью, "
            + "а какие записи есть только в старой или только в новой папке.")
    ];

    /// <summary>
    /// Ищет инструмент по идентификатору. Если такого нет (например, в старых настройках), возвращает первый.
    /// </summary>
    public static ToolInfo FindOrDefault(string? id) =>
        All.FirstOrDefault(tool => tool.Id == id) ?? All[0];
}
