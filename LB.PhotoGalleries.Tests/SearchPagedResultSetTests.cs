using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;

namespace LB.PhotoGalleries.Tests;

public class SearchPagedResultSetTests
{
    private static SearchPagedResultSet CreditResults(string credit) => new()
    {
        Credit = credit, SearchResultsType = SearchResultsType.Images, PageSize = 21, CurrentPage = 1, TotalImageResults = 100
    };

    [Fact]
    public void CreditSearch_KeepsTheCreditInEveryLink()
    {
        var results = CreditResults("Andrew Harbron");

        Assert.Equal("/search?credit=Andrew%20Harbron&t=images&p=2", results.BuildSearchQueryString(2));
        Assert.Equal("/search?credit=Andrew%20Harbron&t=images&s=popularity", results.BuildSearchQueryString(QuerySortBy.Popularity));
        Assert.Equal("/search?credit=Andrew%20Harbron&t=images&r=lastyear", results.BuildSearchQueryString(QueryRange.LastYear));
    }

    [Theory]
    [InlineData("Andrew&7", "/search?credit=Andrew%267&t=images")]
    [InlineData("AndyP69 & Chris", "/search?credit=AndyP69%20%26%20Chris&t=images")]
    [InlineData("Andrew (&7) Harbron", "/search?credit=Andrew%20%28%267%29%20Harbron&t=images")]
    public void CreditSearch_EncodesTheCredit(string credit, string expected) =>
        Assert.Equal(expected, CreditResults(credit).BuildSearchQueryString(1));

    [Fact]
    public void TermSearch_EncodesTheTerm()
    {
        var results = new SearchPagedResultSet { SearchTerm = "r&d", PageSize = 21, CurrentPage = 1 };
        Assert.Equal("/search?q=r%26d", results.BuildSearchQueryString(1));
        Assert.Equal("/search?q=r%26d&t=galleries", results.BuildSearchQueryString(SearchResultsType.Galleries));
    }
}
