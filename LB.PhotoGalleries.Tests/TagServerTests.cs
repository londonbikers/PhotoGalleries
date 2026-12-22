using LB.PhotoGalleries.Application.Servers;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;

namespace LB.PhotoGalleries.Tests;

public class TagServerTests
{
    private static readonly List<TagCount> Tags =
    [
        new() { Tag = "honda", Photos = 5 },
        new() { Tag = "honda racing", Photos = 1 },
        new() { Tag = "bsb", Photos = 9 },
        new() { Tag = "assen", Photos = 5 }
    ];

    private static string[] Names(string? search, bool usedOnce, TagSortBy sortBy, bool descending) =>
        TagServer.FilterAndSort(Tags, search, usedOnce, sortBy, descending).Select(t => t.Tag).ToArray();

    [Fact]
    public void FilterAndSort_SortsByPhotosThenName()
    {
        Assert.Equal(["bsb", "assen", "honda", "honda racing"], Names(null, false, TagSortBy.Photos, true));
        Assert.Equal(["honda racing", "assen", "honda", "bsb"], Names(null, false, TagSortBy.Photos, false));
        Assert.Equal(["assen", "bsb", "honda", "honda racing"], Names("", false, TagSortBy.Name, false));
    }

    [Fact]
    public void FilterAndSort_SearchesPartOfATagIgnoringCase()
    {
        Assert.Equal(["honda", "honda racing"], Names(" HONDA ", false, TagSortBy.Photos, true));
        Assert.Equal(["honda racing"], Names("honda", true, TagSortBy.Photos, true));
        Assert.Empty(Names("ducati", false, TagSortBy.Photos, true));
    }

    [Theory]
    [InlineData(1, 1, new[] { 1, 2 })]
    [InlineData(3, 3, new[] { 5 })]
    [InlineData(99, 3, new[] { 5 })]
    [InlineData(-1, 1, new[] { 1, 2 })]
    public void Page_GivesTheNearestPageThatExists(int requested, int actual, int[] expected)
    {
        var page = TagServer.Page([1, 2, 3, 4, 5], requested, 2);

        Assert.Equal(actual, page.CurrentPage);
        Assert.Equal(expected, page.Results);
        Assert.Equal(5, page.TotalResults);
    }

    [Fact]
    public void Page_CopesWithNoItems()
    {
        var page = TagServer.Page(new List<int>(), 1, 50);

        Assert.Empty(page.Results);
        Assert.Equal(0, page.TotalPages);
    }
}
