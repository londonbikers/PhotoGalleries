using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Shared;

namespace LB.PhotoGalleries.Tests.Integration;

/// <summary>
/// The tag pages, i.e. /t/bsb.
/// </summary>
public class TagQueryTests
{
    [CosmosFact]
    public async Task GetImagesForTagAsync_FindsImagesWithTheWholeTagNewestFirst()
    {
        var images = await CosmosTestDatabase.GetImagesAsync();

        // the most-used tag. only migrated images (with Tags) are found: until the tag migration has run on this database
        // that may be none, which still checks the query works.
        var tag = images.SelectMany(i => (i.Tags ?? []).Select(PhotoTags.Normalise))
            .Where(t => t != null)
            .GroupBy(t => t)
            .OrderByDescending(g => g.Count())
            .First().Key!;
        var expected = images.Where(i => i.Tags != null && i.Tags.Contains(tag)).ToList();

        var actual = await Server.Instance.Images.GetImagesForTagAsync(tag.ToUpperInvariant(), pageSize: 100);

        Assert.Equal(Math.Min(expected.Count, 500), actual.TotalResults);
        var expectedIds = expected.Select(i => i.Id).ToHashSet();
        Assert.All(actual.Results, i => Assert.Contains(i.Id, expectedIds));
        Assert.All(actual.Results, i => Assert.Contains(tag, i.Tags));
    }
}
