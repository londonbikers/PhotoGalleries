using LB.PhotoGalleries.Application;

namespace LB.PhotoGalleries.Tests.Integration;

/// <summary>
/// The admin tags pages: how many photos have each tag, and which photos don't have any.
/// </summary>
public class TagStatsQueryTests
{
    [CosmosFact]
    public async Task GetStatsAsync_CountsEveryTagAndUntaggedPhoto()
    {
        var images = await CosmosTestDatabase.GetImagesAsync();
        var expected = images.SelectMany(i => (i.Tags ?? []).Distinct()).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());

        var stats = await Server.Instance.Tags.GetStatsAsync();

        Assert.Equal(expected.OrderBy(t => t.Key), stats.Tags.ToDictionary(t => t.Tag, t => t.Photos).OrderBy(t => t.Key));
        Assert.Equal(images.Count, stats.TotalPhotos);
        Assert.Equal(images.Count(i => i.Tags == null || i.Tags.Count == 0), stats.UntaggedPhotos);
        Assert.Same(stats, await Server.Instance.Tags.GetStatsAsync());
    }

    [CosmosFact]
    public async Task GetUntaggedImagesAsync_PagesThroughAGallerysUntaggedPhotos()
    {
        var gallery = (await Server.Instance.Tags.GetStatsAsync()).UntaggedGalleries.First();

        var ids = new HashSet<string>();
        var pageNumber = 1;
        int pages;
        do
        {
            var page = await Server.Instance.Tags.GetUntaggedImagesAsync(gallery.GalleryId, pageNumber, 25);
            Assert.All(page.Results, i => Assert.Empty(i.Tags));
            Assert.All(page.Results, i => Assert.True(ids.Add(i.Id), $"{i.Id} is on more than one page"));
            pages = page.TotalPages;
        } while (++pageNumber <= pages);

        Assert.Equal(gallery.UntaggedPhotos, ids.Count);
    }
}
