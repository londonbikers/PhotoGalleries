using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Models.Utilities;
using LB.PhotoGalleries.Shared;
using Microsoft.Azure.Cosmos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Application.Servers;

/// <summary>
/// Figures about the tags on photos, for the admin pages. Tags belong to photos (Image.Tags): there's no list of them
/// anywhere, so they have to be counted across every photo.
/// </summary>
public class TagServer
{
    #region members
    /// <summary>
    /// A photo without tags. Most have no Tags property at all rather than an empty list, and ARRAY_LENGTH() of a property
    /// that isn't there is undefined, not 0, so both need checking.
    /// </summary>
    private const string UntaggedClause = "(NOT IS_DEFINED(i.Tags) OR IS_NULL(i.Tags) OR ARRAY_LENGTH(i.Tags) = 0)";

    /// <summary>
    /// How long to keep the counts for. Counting reads every photo's tags, so it's too expensive to do for each page view.
    /// </summary>
    private static readonly TimeSpan StatsLifetime = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _statsLock = new(1, 1);
    private volatile TagStats _stats;
    #endregion

    #region constructors
    internal TagServer()
    {
    }
    #endregion

    #region public methods
    /// <summary>
    /// Returns how many photos have each tag and which galleries have photos without any. Counted at most once an hour,
    /// unless asked to refresh.
    /// </summary>
    /// <param name="refresh">Count again now, even if there's a recent count.</param>
    public async Task<TagStats> GetStatsAsync(bool refresh = false)
    {
        var before = _stats;
        if (!refresh && IsCurrent(before))
            return before;

        await _statsLock.WaitAsync();
        try
        {
            // someone else may have counted while this was waiting
            var now = _stats;
            if (now != before && IsCurrent(now))
                return now;

            return _stats = await CountAsync();
        }
        finally
        {
            _statsLock.Release();
        }
    }

    /// <summary>
    /// Updates the counts after a tag change has changed some photos, which saves counting every photo again.
    /// </summary>
    /// <param name="change">The change being made.</param>
    /// <param name="photos">The photos just changed, with the tags they had before.</param>
    internal void UpdateStats(TagChange change, List<TagChangePhoto> photos)
    {
        var stats = _stats;
        if (stats == null)
            return;

        // photos left without tags change the galleries' counts too, so those need counting again
        _stats = photos.Any(p => TagChangeServer.GetChangedTags(p.Tags, change).Count == 0) ? null : ApplyChange(stats, change, photos);
    }

    /// <summary>
    /// Returns the counts as they are after a change to some photos.
    /// </summary>
    public static TagStats ApplyChange(TagStats stats, TagChange change, List<TagChangePhoto> photos)
    {
        var counts = stats.Tags.ToDictionary(t => t.Tag, t => t.Photos);
        counts[change.From] = counts.GetValueOrDefault(change.From) - photos.Count;
        foreach (var tag in change.To)
            counts[tag] = counts.GetValueOrDefault(tag) + photos.Count(p => !p.Tags.Contains(tag));

        return new TagStats
        {
            Counted = stats.Counted,
            TotalPhotos = stats.TotalPhotos,
            UntaggedGalleries = stats.UntaggedGalleries,
            Tags = FilterAndSort(counts.Where(c => c.Value > 0).Select(c => new TagCount { Tag = c.Key, Photos = c.Value }), null, false, TagSortBy.Photos, true)
        };
    }

    /// <summary>
    /// Returns a page of the tags in use.
    /// </summary>
    /// <param name="search">Only tags containing this, if supplied.</param>
    /// <param name="usedOnce">Only tags that are on a single photo. These are often misspellings.</param>
    public async Task<PagedResultSet<TagCount>> GetTagsAsync(string search, bool usedOnce, TagSortBy sortBy, bool descending, int page, int pageSize)
    {
        var stats = await GetStatsAsync();
        return Page(FilterAndSort(stats.Tags, search, usedOnce, sortBy, descending), page, pageSize);
    }

    /// <summary>
    /// Returns a page of the galleries that have photos without tags, those with the most first.
    /// </summary>
    public async Task<PagedResultSet<UntaggedGallery>> GetUntaggedGalleriesAsync(int page, int pageSize)
    {
        var stats = await GetStatsAsync();
        return Page(stats.UntaggedGalleries, page, pageSize);
    }

    /// <summary>
    /// Returns a page of the photos in a gallery that don't have any tags, oldest first. Always up to date, unlike the counts.
    /// </summary>
    public async Task<PagedResultSet<Image>> GetUntaggedImagesAsync(string galleryId, int page, int pageSize)
    {
        ArgumentException.ThrowIfNullOrEmpty(galleryId);
        var container = Server.Instance.Database.GetContainer(Constants.ImagesContainerName);
        var options = new QueryRequestOptions { PartitionKey = new PartitionKey(galleryId) };

        var total = 0;
        var countQuery = new QueryDefinition($"SELECT VALUE COUNT(1) FROM i WHERE {UntaggedClause}");
        using (var iterator = container.GetItemQueryIterator<int>(countQuery, requestOptions: options))
            while (iterator.HasMoreResults)
                total += (await iterator.ReadNextAsync()).Sum();

        var results = new PagedResultSet<Image> { PageSize = pageSize, TotalResults = total };
        results.CurrentPage = Math.Clamp(page, 1, Math.Max(results.TotalPages, 1));
        if (total == 0)
            return results;

        var query = new QueryDefinition($"SELECT * FROM i WHERE {UntaggedClause} ORDER BY i.Created OFFSET @offset LIMIT @limit")
            .WithParameter("@offset", (results.CurrentPage - 1) * pageSize)
            .WithParameter("@limit", pageSize);
        using (var iterator = container.GetItemQueryIterator<Image>(query, requestOptions: options))
            while (iterator.HasMoreResults)
                results.Results.AddRange(await iterator.ReadNextAsync());

        return results;
    }

    /// <summary>
    /// Filters and sorts tags. Tags used the same number of times are in name order.
    /// </summary>
    public static List<TagCount> FilterAndSort(IEnumerable<TagCount> tags, string search, bool usedOnce, TagSortBy sortBy, bool descending)
    {
        var term = PhotoTags.Normalise(search);
        if (term != null)
            tags = tags.Where(t => t.Tag.Contains(term, StringComparison.Ordinal));
        if (usedOnce)
            tags = tags.Where(t => t.Photos == 1);

        return (sortBy, descending) switch
        {
            (TagSortBy.Name, false) => tags.OrderBy(t => t.Tag, StringComparer.Ordinal).ToList(),
            (TagSortBy.Name, true) => tags.OrderByDescending(t => t.Tag, StringComparer.Ordinal).ToList(),
            (_, false) => tags.OrderBy(t => t.Photos).ThenBy(t => t.Tag, StringComparer.Ordinal).ToList(),
            _ => tags.OrderByDescending(t => t.Photos).ThenBy(t => t.Tag, StringComparer.Ordinal).ToList()
        };
    }

    /// <summary>
    /// Returns one page of a list. Pages that don't exist give the nearest one that does.
    /// </summary>
    public static PagedResultSet<T> Page<T>(List<T> items, int page, int pageSize)
    {
        var results = new PagedResultSet<T> { PageSize = pageSize, TotalResults = items.Count };
        results.CurrentPage = Math.Clamp(page, 1, Math.Max(results.TotalPages, 1));
        results.Results.AddRange(items.Skip((results.CurrentPage - 1) * pageSize).Take(pageSize));
        return results;
    }
    #endregion

    #region private methods
    private static bool IsCurrent(TagStats stats) => stats != null && DateTime.UtcNow - stats.Counted < StatsLifetime;

    private static async Task<TagStats> CountAsync()
    {
        // one at a time, not together: the databases share a small amount of throughput with the public site
        var tags = await Server.QueryAsync<TagCount>(Constants.ImagesContainerName,
            new QueryDefinition("SELECT t AS Tag, COUNT(1) AS Photos FROM i JOIN t IN i.Tags GROUP BY t"));
        var totals = await Server.QueryAsync<GalleryCount>(Constants.ImagesContainerName,
            new QueryDefinition("SELECT i.GalleryId, COUNT(1) AS Photos FROM i GROUP BY i.GalleryId"));
        var untagged = await Server.QueryAsync<GalleryCount>(Constants.ImagesContainerName,
            new QueryDefinition($"SELECT i.GalleryId, COUNT(1) AS Photos FROM i WHERE {UntaggedClause} GROUP BY i.GalleryId"));
        var galleries = (await Server.QueryAsync<Gallery>(Constants.GalleriesContainerName,
            new QueryDefinition("SELECT g.id, g.CategoryId, g.Name, g.Created FROM g"))).ToDictionary(g => g.Id);

        var totalsByGallery = totals.ToDictionary(t => t.GalleryId, t => t.Photos);
        return new TagStats
        {
            Counted = DateTime.UtcNow,
            TotalPhotos = totals.Sum(t => t.Photos),
            Tags = FilterAndSort(tags, null, false, TagSortBy.Photos, true),
            UntaggedGalleries = untagged.Select(u =>
                {
                    var gallery = galleries.GetValueOrDefault(u.GalleryId);
                    return new UntaggedGallery
                    {
                        GalleryId = u.GalleryId,
                        CategoryId = gallery?.CategoryId,
                        Name = gallery?.Name,
                        Created = gallery?.Created,
                        UntaggedPhotos = u.Photos,
                        TotalPhotos = totalsByGallery.GetValueOrDefault(u.GalleryId, u.Photos)
                    };
                })
                .OrderByDescending(g => g.UntaggedPhotos).ThenByDescending(g => g.Created).ToList()
        };
    }

    private class GalleryCount
    {
        public string GalleryId { get; set; }
        public int Photos { get; set; }
    }
    #endregion
}
