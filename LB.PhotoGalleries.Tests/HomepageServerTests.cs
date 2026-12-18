using LB.PhotoGalleries.Application.Servers;
using LB.PhotoGalleries.Models;

namespace LB.PhotoGalleries.Tests;

public class HomepageServerTests
{
    private static Gallery G(string id, int year, int month, int day, int imageCount = 10, int commentCount = 0, bool hasThumbnail = true) => new()
    {
        Id = id,
        Name = id,
        Created = new DateTime(year, month, day, 12, 0, 0),
        ImageCount = imageCount,
        CommentCount = commentCount,
        ThumbnailFiles = hasThumbnail ? new ImageFiles { OriginalId = id + "-thumb" } : null
    };

    [Theory]
    [InlineData(12, 18, 12, 18, 0)]
    [InlineData(12, 18, 12, 21, 3)]
    [InlineData(12, 30, 1, 2, 3)]
    [InlineData(1, 1, 12, 31, 1)]
    [InlineData(2, 29, 3, 1, 1)]
    public void DaysApart_IgnoresTheYearAndWrapsAroundNewYear(int monthA, int dayA, int monthB, int dayB, int expected)
    {
        var a = new DateTime(monthA == 2 && dayA == 29 ? 2008 : 2010, monthA, dayA);
        var b = new DateTime(2021, monthB, dayB);
        Assert.Equal(expected, HomepageServer.DaysApart(a, b));
    }

    [Fact]
    public void GetOnThisDay_PrefersTheExactDateAndTakesOnePerYear()
    {
        var today = new DateTime(2026, 12, 18);
        var galleries = new[]
        {
            G("2019-exact", 2019, 12, 18), G("2019-near", 2019, 12, 17, imageCount: 99),
            G("2014-exact", 2014, 12, 18), G("2009-exact", 2009, 12, 18), G("2004-exact", 2004, 12, 18),
            G("2010-far", 2010, 6, 1)
        };

        var result = HomepageServer.GetOnThisDay(galleries, today, 4, out var windowDays);

        Assert.Equal(0, windowDays);
        Assert.Equal(["2019-exact", "2014-exact", "2009-exact", "2004-exact"], result.Select(g => g.Id));
    }

    [Fact]
    public void GetOnThisDay_WidensTheWindowUntilEnoughYearsAreFound()
    {
        var today = new DateTime(2026, 1, 2);
        var galleries = new[] { G("a", 2020, 1, 2), G("b", 2019, 12, 30), G("c", 2015, 1, 8), G("d", 2012, 1, 15), G("e", 2008, 7, 1) };

        var result = HomepageServer.GetOnThisDay(galleries, today, 4, out var windowDays);

        Assert.Equal(14, windowDays);
        Assert.Equal(["a", "b", "c", "d"], result.Select(g => g.Id));
    }

    [Fact]
    public void GetOnThisDay_LeavesOutThisYearAndSpreadsManyYearsAcrossTheArchive()
    {
        var today = new DateTime(2026, 5, 10);
        var galleries = Enumerable.Range(2002, 25).Select(y => G(y.ToString(), y, 5, 10)).ToList();

        var result = HomepageServer.GetOnThisDay(galleries, today, 4, out _);

        // 2002–2025 match (this year's is left out), sampled across the whole run, newest first
        Assert.Equal(["2025", "2017", "2010", "2002"], result.Select(g => g.Id));
    }

    [Fact]
    public void GetOnThisDay_ReturnsWhatItCanWhenTooFewYearsMatch()
    {
        var result = HomepageServer.GetOnThisDay([G("a", 2010, 3, 1)], new DateTime(2026, 9, 1), 4, out var windowDays);

        Assert.Empty(result);
        Assert.Equal(31, windowDays);
    }

    [Fact]
    public void GetYears_CountsGalleriesAndPicksTheMostCommentedWithAThumbnailAsCover()
    {
        var galleries = new[]
        {
            G("a", 2010, 1, 1, commentCount: 5), G("b", 2010, 6, 1, commentCount: 50, hasThumbnail: false), G("c", 2010, 9, 1, commentCount: 9),
            G("d", 2012, 3, 3)
        };

        var years = HomepageServer.GetYears(galleries);

        Assert.Equal([2012, 2010], years.Select(y => y.Year));
        Assert.Equal(3, years[1].GalleryCount);
        Assert.Equal("c", years[1].Cover.Id);
    }

    [Fact]
    public void PickRandom_ReturnsDistinctItemsUpToTheCount()
    {
        var items = Enumerable.Range(1, 50).ToList();

        var picked = HomepageServer.PickRandom(items, 12, new Random(1));

        Assert.Equal(12, picked.Count);
        Assert.Equal(12, picked.Distinct().Count());
        Assert.All(picked, p => Assert.Contains(p, items));
        Assert.Equal(3, HomepageServer.PickRandom([1, 2, 3], 12, new Random(1)).Count);
    }
}
