using LB.PhotoGalleries.Application.Servers;
using LB.PhotoGalleries.Models;

namespace LB.PhotoGalleries.Tests.Integration;

/// <summary>
/// The categories cache, loaded on first use.
/// </summary>
public class CategoryCacheTests
{
    /// <summary>
    /// After a restart, requests arriving together used to load the categories into the same list at once,
    /// duplicating every category until the next restart. The homepage's lookup of the racing category then failed on every request.
    /// </summary>
    [CosmosFact]
    public async Task Categories_LoadedByConcurrentRequests_HasNoDuplicatesOrPartialLists()
    {
        await CosmosTestDatabase.InitialiseAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var server = new CategoryServer();
            const int requests = 16;
            using var start = new Barrier(requests);

            var results = new List<Category>[requests];
            Parallel.For(0, requests, new ParallelOptions { MaxDegreeOfParallelism = requests }, i =>
            {
                start.SignalAndWait();
                results[i] = server.Categories;
            });

            var expectedCount = results[0].Count;
            Assert.True(expectedCount > 0, "no categories loaded");
            Assert.All(results, categories =>
            {
                Assert.Equal(expectedCount, categories.Count);
                Assert.Equal(categories.Count, categories.Select(c => c.Id).Distinct().Count());
            });
        }
    }
}
