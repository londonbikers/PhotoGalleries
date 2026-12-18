using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Cosmos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Administrator")]
public class FavouritesController : Controller
{
    private const int MostFavouritedCount = 6;

    // GET: /admin/favourites?a=saved&u=userid&p=2&n=100
    public async Task<ActionResult> Index(string a, string u, int p = 1, int? n = null)
    {
        var pageSize = Helpers.GetAdminPageSize(n);
        FavouriteAction? action = a?.ToLowerInvariant() switch
        {
            "saved" => FavouriteAction.Saved,
            "removed" => FavouriteAction.Removed,
            _ => null
        };

        var favourites = Server.Instance.Favourites;
        var weekAgo = DateTime.UtcNow.AddDays(-7);
        var activityTask = favourites.GetActivityAsync(action, u, p, pageSize);
        var totalTask = favourites.GetTotalFavouriteCountAsync();
        var savedTask = favourites.GetActivityCountSinceAsync(FavouriteAction.Saved, weekAgo);
        var removedTask = favourites.GetActivityCountSinceAsync(FavouriteAction.Removed, weekAgo);
        var mostFavouritedTask = favourites.GetMostFavouritedAsync(MostFavouritedCount);
        await Task.WhenAll(activityTask, totalTask, savedTask, removedTask, mostFavouritedTask);

        var activity = activityTask.Result;
        var mostFavourited = mostFavouritedTask.Result;

        // the photos, galleries and people the page mentions, each read once
        var images = await GetImagesAsync(activity.Results.Select(x => (x.GalleryId, x.ImageId)).Concat(mostFavourited.Select(x => (x.GalleryId, x.ImageId))));
        var userIds = activity.Results.Select(x => x.UserId).Append(u).Where(id => id != null).Distinct().ToList();

        ViewData.Model = activity;
        ViewData["images"] = images;
        ViewData["galleries"] = await GetGalleriesAsync(images.Values);
        ViewData["users"] = (await Server.Instance.Users.GetUsersByIdsAsync(userIds)).ToDictionary(user => user.Id);
        ViewData["mostFavourited"] = mostFavourited;
        ViewData["totalFavourites"] = totalTask.Result;
        ViewData["savedThisWeek"] = savedTask.Result;
        ViewData["removedThisWeek"] = removedTask.Result;
        ViewData["action"] = action;
        ViewData["userId"] = u;
        ViewData["pageSize"] = pageSize;
        return View();
    }

    /// <summary>
    /// Reads each photo once. Photos that have since been deleted are left out.
    /// </summary>
    private static async Task<Dictionary<string, Image>> GetImagesAsync(IEnumerable<(string GalleryId, string ImageId)> ids)
    {
        var distinctIds = ids.Distinct().ToList();
        var images = await Task.WhenAll(distinctIds.Select(id => Server.Instance.Images.GetImageAsync(id.GalleryId, id.ImageId)));
        return images.Where(image => image != null).GroupBy(image => image.Id).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>
    /// Reads the galleries the photos are in, once each, for showing gallery names. Galleries that can't be found are left out.
    /// </summary>
    private static async Task<Dictionary<string, Gallery>> GetGalleriesAsync(IEnumerable<Image> images)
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
}
