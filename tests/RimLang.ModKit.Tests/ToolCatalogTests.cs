using RimLang.ModKit.Logic;
using System.Linq;

namespace RimLang.ModKit.Tests;

public class ToolCatalogTests
{
    [Fact]
    public void All_ContainsSevenToolsWithUniqueIds()
    {
        Assert.Equal(7, ToolCatalog.All.Count);
        Assert.Equal(ToolCatalog.All.Count, ToolCatalog.All.Select(tool => tool.Id).Distinct().Count());
    }

    [Fact]
    public void All_EveryToolHasTitleAndDescription()
    {
        Assert.All(ToolCatalog.All, tool =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        });
    }

    [Fact]
    public void All_ToolsOfOneGroupGoTogether()
    {
        // Окно строит дерево через GroupBy: если группа встретится дважды вперемешку,
        // порядок в списке разойдётся с порядком в каталоге.
        string[] groupsInOrder = ToolCatalog.All.Select(tool => tool.Group).ToArray();
        string[] collapsed = groupsInOrder.Where((group, i) => i == 0 || groupsInOrder[i - 1] != group).ToArray();

        Assert.Equal(collapsed.Distinct().Count(), collapsed.Length);
    }

    [Fact]
    public void FindOrDefault_KnownId_ReturnsThatTool()
    {
        ToolInfo tool = ToolCatalog.FindOrDefault("comments");

        Assert.Equal("Комментарии EN", tool.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("removed-tool")]
    public void FindOrDefault_UnknownId_ReturnsFirstTool(string? id)
    {
        Assert.Same(ToolCatalog.All[0], ToolCatalog.FindOrDefault(id));
    }
}
