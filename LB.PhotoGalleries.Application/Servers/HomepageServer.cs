using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Utilities;
using Microsoft.Azure.Cosmos;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Application.Servers;

/// <summary>
/// Supplies the homepage's changing sections (a hero photo, on this day, most viewed photos, browse by year).
/// The site is an archive now, so these keep it feeling alive without new galleries being published.
/// Everything comes from two queries that are cached in memory for an hour, so the homepage stays cheap to serve.
/// </summary>
public class HomepageServer
{
    #region members
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How many of the most viewed photos to choose from. Big enough that the homepage varies, small enough that they're all good.
    /// </summary>
    private const int PopularPoolSize = 200;

    /// <summary>
    /// How far either side of today's date to look for galleries, widening until enough years are found.
    /// </summary>
    private static readonly int[] OnThisDayWindows = [0, 3, 7, 14, 31];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private List<Gallery> _activeGalleries;
    private List<ImageSummary> _popularImages;
    private DateTime _expires = DateTime.MinValue;
    #endregion

    #region constructors
    internal HomepageServer()
    {
    }
    #endregion

    #region public methods
    /// <summary>
    /// Every active gallery, without comments or descriptions. Cached for an hour.
    /// </summary>
    public async Task<IReadOnlyList<Gallery>> GetActiveGalleriesAsync()
    {
        await EnsureCacheAsync();
        return _activeGalleries;
    }

    /// <summary>
    /// The most viewed photos in active galleries, most viewed first. Cached for an hour.
    /// </summary>
    public async Task<IReadOnlyList<ImageSummary>> GetPopularImagesAsync()
    {
        await EnsureCacheAsync();
        return _popularImages;
    }

    /// <summary>
    /// Chooses galleries published on or near this day in past years, one per year, newest year first.
    /// When more years match than are wanted, they are spread across the archive rather than all being recent.
    /// </summary>
    /// <param name="windowDays">How many days either side of today the galleries are from, 0 meaning today's date exactly.</param>
    public static List<Gallery> GetOnThisDay(IEnumerable<Gallery> galleries, DateTime today, int count, out int windowDays)
    {
        var pastGalleries = galleries.Where(g => g.Created.Year < today.Year).ToList();
        windowDays = 0;
        List<Gallery> perYear = [];

        foreach (var window in OnThisDayWindows)
        {
            windowDays = window;
            perYear = pastGalleries
                .Select(g => new { Gallery = g, Distance = DaysApart(g.Created, today) })
                .Where(x => x.Distance <= window)
                .GroupBy(x => x.Gallery.Created.Year)
                .Select(year => year.OrderBy(x => x.Distance).ThenByDescending(x => x.Gallery.ImageCount).First().Gallery)
                .OrderByDescending(g => g.Created.Year)
                .ToList();

            if (perYear.Count >= count)
                break;
        }

        return SpreadEvenly(perYear, count);
    }

    /// <summary>
    /// Groups galleries by the year they were published, newest year first.
    /// Each year's cover is its most commented gallery that has a thumbnail.
    /// </summary>
    public static List<YearSummary> GetYears(IEnumerable<Gallery> galleries)
    {
        return galleries
            .GroupBy(g => g.Created.Year)
            .OrderByDescending(year => year.Key)
            .Select(year => new YearSummary
            {
                Year = year.Key,
                GalleryCount = year.Count(),
                Cover = year
                    .Where(g => !string.IsNullOrEmpty(g.ThumbnailFiles?.OriginalId))
                    .OrderByDescending(g => g.CommentCount)
                    .ThenByDescending(g => g.Created)
                    .FirstOrDefault()
            })
            .ToList();
    }

    /// <summary>
    /// Returns up to count items from the list in a random order, without repeats.
    /// </summary>
    public static List<T> PickRandom<T>(IEnumerable<T> items, int count, Random random)
    {
        var pool = items.ToList();
        for (var i = 0; i < Math.Min(count, pool.Count); i++)
        {
            var j = random.Next(i, pool.Count);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        return pool.Take(count).ToList();
    }
    #endregion

    #region private methods
    private async Task EnsureCacheAsync()
    {
        if (DateTime.UtcNow < _expires)
            return;

        await _refreshLock.WaitAsync();
        try
        {
            // another request may have refreshed the cache while this one waited
            if (DateTime.UtcNow < _expires)
                return;

            var galleries = await Server.QueryAsync<Gallery>(Constants.GalleriesContainerName, new QueryDefinition(
                "SELECT c.id, c.CategoryId, c.Name, c.Created, c.ThumbnailFiles, c.ImageCount, c.CommentCount FROM c WHERE c.Active = true"));

            // there's no way to tell from an image whether its gallery is active, so get more than needed and leave out the inactive ones
            var activeGalleryIds = galleries.Select(g => g.Id).ToHashSet();
            var images = await Server.QueryAsync<ImageSummary>(Constants.ImagesContainerName, new QueryDefinition(
                    "SELECT TOP @max i.id AS Id, i.GalleryId, i.GalleryCategoryId, i.Name, i.Views, i.Files, i.Metadata.Width, i.Metadata.Height FROM i ORDER BY i.Views DESC")
                .WithParameter("@max", PopularPoolSize * 2));

            _activeGalleries = galleries;
            _popularImages = images.Where(i => activeGalleryIds.Contains(i.GalleryId)).Take(PopularPoolSize).ToList();
            _expires = DateTime.UtcNow + CacheDuration;
            Log.Information($"HomepageServer: cached {_activeGalleries.Count} active galleries and {_popularImages.Count} popular images");
        }
        catch (Exception ex) when (_activeGalleries != null)
        {
            // keep showing what we had rather than breaking the homepage, and try again soon
            Log.Error(ex, "HomepageServer: couldn't refresh the cache, keeping the previous data");
            _expires = DateTime.UtcNow + RetryAfterFailure;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// How many days apart two dates are in the calendar, ignoring the year, i.e. 30 Dec and 2 Jan are 3 days apart.
    /// </summary>
    public static int DaysApart(DateTime a, DateTime b)
    {
        // use a leap year so 29 February has a place
        var dayA = new DateTime(2000, a.Month, a.Day).DayOfYear;
        var dayB = new DateTime(2000, b.Month, b.Day).DayOfYear;
        var difference = Math.Abs(dayA - dayB);
        return Math.Min(difference, 366 - difference);
    }

    /// <summary>
    /// Picks count items spread evenly through the list, keeping the first and last, so a long run of years is sampled across its whole length.
    /// </summary>
    private static List<T> SpreadEvenly<T>(List<T> items, int count)
    {
        if (items.Count <= count)
            return items;

        if (count == 1)
            return [items[0]];

        return Enumerable.Range(0, count)
            .Select(n => items[(int)Math.Round(n * (items.Count - 1) / (double)(count - 1))])
            .ToList();
    }
    #endregion
}
