using RimLang.UpdateGameText.Logic;
using System.IO;
using System.Linq;

namespace RimLang.UpdateGameText.Tests;

public class GameFolderTests
{
    [Theory]
    [InlineData("Russian")]
    [InlineData("Russian (GitHub)")]
    public void IsValidLanguageName_ReasonableNames_AreAccepted(string name) =>
        Assert.True(GameFolder.IsValidLanguageName(name));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("..\\Core")]
    [InlineData("a\0b")]
    public void IsValidLanguageName_EmptyOrPathLikeNames_AreRejected(string name) =>
        Assert.False(GameFolder.IsValidLanguageName(name));

    [Fact]
    public void HasDataFolder_ReflectsPresenceOfDataFolder()
    {
        using var dir = new TempDirectory();
        Assert.False(GameFolder.HasDataFolder(dir.Path));

        Directory.CreateDirectory(Path.Combine(dir.Path, "Data"));

        Assert.True(GameFolder.HasDataFolder(dir.Path));
    }

    [Fact]
    public void CanUpdate_RequiresGameFolderRepositoryAndValidLanguage()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data"));

        Assert.True(GameFolder.CanUpdate(dir.Path, "Ludeon/RimWorld-ru", "Russian"));
        Assert.False(GameFolder.CanUpdate(dir.Path, "", "Russian"));
        Assert.False(GameFolder.CanUpdate(dir.Path, "Ludeon/RimWorld-ru", ".."));
        Assert.False(GameFolder.CanUpdate(Path.Combine(dir.Path, "missing"), "Ludeon/RimWorld-ru", "Russian"));
    }

    [Fact]
    public void FindLanguageFolders_ReturnsOnlyModulesWithThatLanguage()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data", "Core", "Languages", "Russian"));
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data", "Royalty", "Languages", "Russian"));
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data", "Ideology", "Languages", "English"));
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data", "Biotech"));

        var folders = GameFolder.FindLanguageFolders(dir.Path, "Russian");

        Assert.Equal(["Core", "Royalty"], folders.Select(f => f.ModuleName).Order().ToArray());
        Assert.All(folders, f => Assert.True(Directory.Exists(f.LanguagePath)));
    }

    [Fact]
    public void FindLanguageFolders_InvalidLanguage_ReturnsEmpty()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data", "Core", "Languages"));

        Assert.Empty(GameFolder.FindLanguageFolders(dir.Path, ".."));
    }

    [Fact]
    public void FindLanguageFolders_NoDataFolder_ReturnsEmpty()
    {
        using var dir = new TempDirectory();

        Assert.Empty(GameFolder.FindLanguageFolders(dir.Path, "Russian"));
    }

    [Fact]
    public void DeleteLanguageFolders_RemovesOnlyThoseFolders()
    {
        using var dir = new TempDirectory();
        dir.WriteFile("Data/Core/Languages/Russian/Keyed/a.xml", "<x/>");
        string english = dir.WriteFile("Data/Core/Languages/English/Keyed/a.xml", "<x/>");
        var folders = GameFolder.FindLanguageFolders(dir.Path, "Russian");

        GameFolder.DeleteLanguageFolders(folders);

        Assert.False(Directory.Exists(Path.Combine(dir.Path, "Data", "Core", "Languages", "Russian")));
        Assert.True(File.Exists(english));
        Assert.True(Directory.Exists(Path.Combine(dir.Path, "Data", "Core")));
    }
}
