using RimLang.Core.Declension;
using RimLang.Core.Models.Morpher;
using RimLang.Core.Processing;
using RimLang.Core.Services;
using RimLang.Core.Tests.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RimLang.Core.Tests.Declension;

public class DeclensionTests
{
    /// <summary>Склонятель-заглушка: возвращает заранее заданные формы без обращения к сети.</summary>
    private sealed class FakeMorpherService : IMorpherService
    {
        public Dictionary<string, WordForms> Forms { get; } = [];

        public List<string> Requests { get; } = [];

        public CancellationTokenSource? CancelAfterFirst { get; init; }

        public Task<int?> GetRequestLimitAsync() => Task.FromResult<int?>(100);

        public Task<WordForms?> GetWordFormsAsync(string word, CancellationToken cancellationToken = default)
        {
            Requests.Add(word);
            CancelAfterFirst?.Cancel();
            return Task.FromResult(Forms.GetValueOrDefault(word));
        }
    }

    private static WordForms Forms(string genitive, string? plural) => new()
    {
        Genitive = genitive,
        Dative = "Д",
        Accusative = "В",
        Instrumental = "Т",
        Prepositional = "П",
        Plural = plural is null ? null : new PluralForms { Nominative = plural }
    };

    [Fact]
    public async Task DeclineAsync_RequestsWordsOneByOneAndGuessesGender()
    {
        var morpher = new FakeMorpherService();
        morpher.Forms["винтовка"] = Forms("винтовки", "винтовки");
        var progress = new List<BatchProgress>();

        IReadOnlyList<DeclinedWord> result = await new DeclensionCreator(morpher).DeclineAsync(
            [new WordEntry("винтовка", "ThingDef"), new WordEntry("космоогонь", "HediffDef")],
            new SyncProgress<BatchProgress>(progress.Add),
            CancellationToken.None);

        Assert.Equal(["винтовка", "космоогонь"], morpher.Requests);
        Assert.Equal(Gender.Female, result[0].Gender);
        Assert.NotNull(result[0].Forms);
        Assert.Equal(Gender.Undefined, result[1].Gender);
        Assert.Null(result[1].Forms);
        Assert.Equal(new BatchProgress(2, 2), progress.Last());
    }

    [Fact]
    public async Task DeclineAsync_Cancelled_ReturnsWhatWasReceived()
    {
        using var cancellation = new CancellationTokenSource();
        var morpher = new FakeMorpherService { CancelAfterFirst = cancellation };

        IReadOnlyList<DeclinedWord> result = await new DeclensionCreator(morpher).DeclineAsync(
            [new WordEntry("а", "ThingDef"), new WordEntry("б", "ThingDef")], null, cancellation.Token);

        Assert.Single(result);
        Assert.Single(morpher.Requests);
    }

    [Fact]
    public void Append_WritesBlocksByDefTypeAndSkipsWordsWithoutForms()
    {
        using var dir = new TempDirectory();
        DeclinedWord[] words =
        [
            new(new WordEntry("винтовка", "ThingDef"), Gender.Female, Forms("винтовки", "винтовки")),
            new(new WordEntry("гравиядро", "ThingDef"), Gender.Neuter, Forms("гравиядра", null)),
            new(new WordEntry("ожоги", "HediffDef"), Gender.Plural, Forms("ожогов", "ожоги")),
            new(new WordEntry("космоогонь", "HediffDef"), Gender.Undefined, null)
        ];

        int written = WordInfoWriter.Append(dir.Path, words);

        Assert.Equal(3, written);
        Assert.Equal(
            "// ThingDef\r\nвинтовка; винтовки; Д; В; Т; П\r\nгравиядро; гравиядра; Д; В; Т; П\r\n\r\n" +
            "// HediffDef\r\nожоги; ожогов; Д; В; Т; П\r\n\r\n",
            File.ReadAllText(Path.Combine(dir.Path, "Case.txt")));
        Assert.Equal(
            "// ThingDef\r\nвинтовка; винтовки\r\n\r\n// HediffDef\r\nожоги; ожоги\r\n\r\n",
            File.ReadAllText(Path.Combine(dir.Path, "Plural.txt")));
        Assert.Equal("// ThingDef\r\nгравиядро\r\n\r\n", File.ReadAllText(Path.Combine(dir.Path, "Gender", "Neuter.txt")));
        Assert.False(File.Exists(Path.Combine(dir.Path, "Gender", "Male.txt")));
        Assert.False(File.Exists(Path.Combine(dir.Path, "Gender", "Undefined.txt")));
    }

    [Fact]
    public void Append_InvalidUtf8WithoutBomRestoresEarlierFiles()
    {
        using var dir = new TempDirectory();
        string casePath = dir.WriteFile("Case.txt", "старое");
        string pluralPath = Path.Combine(dir.Path, "Plural.txt");
        byte[] invalid = [0xC0, 0xC1];
        File.WriteAllBytes(pluralPath, invalid);
        DeclinedWord[] words = [new(new WordEntry("винтовка", "ThingDef"), Gender.Female, Forms("винтовки", "винтовки"))];

        Assert.Throws<IOException>(() => WordInfoWriter.Append(dir.Path, words));
        Assert.Equal(Encoding.UTF8.GetBytes("старое"), File.ReadAllBytes(casePath));
        Assert.Equal(invalid, File.ReadAllBytes(pluralPath));
        Assert.False(File.Exists(Path.Combine(dir.Path, "Gender", "Female.txt")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Append_PreservesUtf16AndRecognizesExistingLineBreak(bool bigEndian)
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "Case.txt");
        Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        const string original = "старое; а; б; в; г; д\r\n";
        File.WriteAllText(path, original, encoding);
        DeclinedWord[] words = [new(new WordEntry("винтовка", "ThingDef"), Gender.Female, Forms("винтовки", null))];

        Assert.Equal(1, WordInfoWriter.Append(dir.Path, words));
        string expected = original + "// ThingDef\r\nвинтовка; винтовки; Д; В; Т; П\r\n\r\n";
        Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes(expected)).ToArray(), File.ReadAllBytes(path));
        Assert.Contains("винтовка", WordInfoWriter.ReadDeclinedWords(dir.Path));
    }

    [Fact]
    public void Append_ToExistingFile_AddsBlockOnNewLineWithoutSecondBom()
    {
        using var dir = new TempDirectory();
        string casePath = dir.WriteFile("Case.txt", "﻿старое; а; б; в; г; д");
        DeclinedWord[] words = [new(new WordEntry("винтовка", "ThingDef"), Gender.Female, Forms("винтовки", null))];

        WordInfoWriter.Append(dir.Path, words);

        byte[] bytes = File.ReadAllBytes(casePath);
        Assert.Equal(1, Enumerable.Range(0, bytes.Length - 2).Count(i => bytes[i] == 0xEF && bytes[i + 1] == 0xBB && bytes[i + 2] == 0xBF));
        Assert.Equal("старое; а; б; в; г; д\r\n// ThingDef\r\nвинтовка; винтовки; Д; В; Т; П\r\n\r\n", File.ReadAllText(casePath));
        Assert.Equal(["винтовка", "старое"], WordInfoWriter.ReadDeclinedWords(dir.Path).Order());
    }

    [Fact]
    public void Append_RestoresOriginalBytesAndRemovesNewFilesIfALaterWriteFails()
    {
        using var dir = new TempDirectory();
        string casePath = dir.WriteFile("Case.txt", "﻿старое; а; б; в; г; д");
        byte[] before = File.ReadAllBytes(casePath);
        string femalePath = Path.Combine(dir.Path, "Gender", "Female.txt");
        int checks = 0;
        DeclinedWord[] words = [new(new WordEntry("винтовка", "ThingDef"), Gender.Female, Forms("винтовки", "винтовки"))];

        Assert.Throws<IOException>(() => WordInfoWriter.Append(dir.Path, words, path =>
        {
            if (path == femalePath && ++checks == 3)
                throw new IOException("Сбой перед записью рода.");
        }));

        Assert.Equal(before, File.ReadAllBytes(casePath));
        Assert.False(File.Exists(Path.Combine(dir.Path, "Plural.txt")));
        Assert.False(File.Exists(femalePath));
    }

    [Fact]
    public void FindFolder_PrefersCommonModule()
    {
        using var dir = new TempDirectory();
        Assert.Equal(Path.Combine(dir.Path, "Languages", "Russian", "WordInfo"), WordInfoWriter.FindFolder(dir.Path, "Russian"));

        Directory.CreateDirectory(Path.Combine(dir.Path, "Common"));
        Assert.Equal(
            Path.Combine(dir.Path, "Common", "Languages", "Russian", "WordInfo"),
            WordInfoWriter.FindFolder(dir.Path, "Russian"));
    }

    /// <summary>IProgress без SynchronizationContext: отчёт приходит сразу, а не в пул потоков.</summary>
    private sealed class SyncProgress<T>(System.Action<T> report) : System.IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
