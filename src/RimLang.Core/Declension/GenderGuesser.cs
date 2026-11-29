namespace RimLang.Core.Declension;

/// <summary>
/// Род слова. Файлы в папке WordInfo\Gender называются так же.
/// </summary>
public enum Gender
{
    Male,
    Female,
    Neuter,
    Plural,

    /// <summary>По окончанию не понять (например, на «ь»): переводчик решает сам.</summary>
    Undefined
}

/// <summary>
/// Угадывает род по окончанию первого слова. В словосочетании первым обычно стоит главное слово
/// («хлопушка с герметиком») или согласованное с ним прилагательное («малый генератор»).
/// </summary>
public static class GenderGuesser
{
    private const string Consonants = "бвгджзйклмнпрстфхцчшщ";

    public static Gender Guess(string word)
    {
        string first = word.Trim().Split(' ', '-')[0];
        if (first.Length == 0)
            return Gender.Undefined;

        char last = char.ToLowerInvariant(first[^1]);

        return last switch
        {
            'а' or 'я' => Gender.Female,
            'о' or 'е' or 'ё' => Gender.Neuter,
            'ы' or 'и' => Gender.Plural,
            _ when Consonants.Contains(last) => Gender.Male,
            _ => Gender.Undefined
        };
    }
}
