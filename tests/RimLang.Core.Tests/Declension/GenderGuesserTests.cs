using RimLang.Core.Declension;

namespace RimLang.Core.Tests.Declension;

public class GenderGuesserTests
{
    [Theory]
    [InlineData("винтовка", Gender.Female)]
    [InlineData("хлопушка с герметиком", Gender.Female)]
    [InlineData("гравиядро", Gender.Neuter)]
    [InlineData("ядерное топливо", Gender.Neuter)]
    [InlineData("ожоги", Gender.Plural)]
    [InlineData("астроогнемёт", Gender.Male)]
    [InlineData("малый генератор", Gender.Male)]
    [InlineData("пилот гравикорабля", Gender.Male)]
    [InlineData("космоогонь", Gender.Undefined)]
    [InlineData("M-16", Gender.Undefined)]
    [InlineData("", Gender.Undefined)]
    public void Guess_ByEndingOfFirstWord(string word, Gender expected)
    {
        Assert.Equal(expected, GenderGuesser.Guess(word));
    }
}
