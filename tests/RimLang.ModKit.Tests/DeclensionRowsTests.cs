using RimLang.Core.Declension;
using RimLang.Core.Models.Morpher;
using RimLang.ModKit.Logic;
using System.Collections.Generic;

namespace RimLang.ModKit.Tests;

public class DeclensionRowsTests
{
    [Fact]
    public void FromCollected_GuessesGenderAndWaitsForForms()
    {
        DeclensionRow row = Assert.Single(DeclensionRows.FromCollected([new WordEntry("винтовка", "ThingDef")]));

        Assert.Equal("женский", row.GenderText);
        Assert.Equal(DeclensionRows.NotRequestedText, row.FormsText);
        Assert.False(row.Failed);
    }

    [Fact]
    public void FromDeclined_ShowsFormsOrFailure()
    {
        var forms = new WordForms { Genitive = "Р", Dative = "Д", Accusative = "В", Instrumental = "Т", Prepositional = "П" };

        IReadOnlyList<DeclensionRow> rows = DeclensionRows.FromDeclined(
        [
            new DeclinedWord(new WordEntry("гравиядро", "ThingDef"), Gender.Neuter, forms),
            new DeclinedWord(new WordEntry("космоогонь", "HediffDef"), Gender.Undefined, null)
        ]);

        Assert.Equal("Р; Д; В; Т; П", rows[0].FormsText);
        Assert.Equal("средний", rows[0].GenderText);
        Assert.True(rows[1].Failed);
        Assert.Equal("не определён", rows[1].GenderText);
    }
}
