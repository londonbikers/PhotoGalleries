using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using System;
using Microsoft.Azure.Cosmos;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Areas.Admin;

/// <summary>
/// Reads the photos and galleries an admin page mentions, once each.
/// </summary>
internal static class AdminLookups
{
    /// <summary>
    /// Reads each photo once, keyed by id. Photos that have since been deleted are left out.
    /// </summary>
    internal static async Task<Dictionary<string, Image>> GetImagesAsync(IEnumerable<(string GalleryId, string ImageId)> ids)
    {
        var distinctIds = ids.Distinct().ToList();
        var images = await Task.WhenAll(distinctIds.Select(id => Server.Instance.Images.GetImageAsync(id.GalleryId, id.ImageId)));
        return images.Where(image => image != null).GroupBy(image => image.Id).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>
    /// Reads the galleries the photos are in, once each, keyed by id, for showing gallery names. Galleries that can't be
    /// found are left out.
    /// </summary>
    internal static async Task<Dictionary<string, Gallery>> GetGalleriesAsync(IEnumerable<Image> images)
    {
        var ids = images.Select(image => (image.GalleryCategoryId, image.GalleryId)).Distinct().ToList();
        var galleries = await Task.WhenAll(ids.Select(async id =>
        {
            try
            {
                return await Server.Instance.Galleries.GetGalleryAsync(id.GalleryCategoryId, id.GalleryId);
            }
            catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }));

        return galleries.Where(gallery => gallery != null).GroupBy(gallery => gallery.Id).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>
    /// A small cropped thumbnail for admin lists, from the 800px file where there is one.
    /// </summary>
    internal static string GetThumbnailUrl(Image image) => image.Files?.Spec800Id != null
        ? $"/di800/{image.Files.Spec800Id}?w=112&h=76&mode=crop"
        : $"/dio/{image.Files?.OriginalId}?w=112&h=76&mode=crop";

    /// <summary>
    /// How long ago something happened, in the short form admin lists use, e.g. "4 min ago" or "3 days ago". Past a week
    /// it's the date.
    /// </summary>
    internal static string GetTimeAgo(DateTime when)
    {
        var span = DateTime.UtcNow - when;
        if (span.TotalMinutes < 1) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} hr{((int)span.TotalHours == 1 ? "" : "s")} ago";
        if (span.TotalDays < 2) return "Yesterday";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} days ago";
        return when.ToString("d MMM yyyy");
    }
}
