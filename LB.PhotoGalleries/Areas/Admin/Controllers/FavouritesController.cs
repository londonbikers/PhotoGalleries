using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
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
        var images = await AdminLookups.GetImagesAsync(activity.Results.Select(x => (x.GalleryId, x.ImageId)).Concat(mostFavourited.Select(x => (x.GalleryId, x.ImageId))));
        var userIds = activity.Results.Select(x => x.UserId).Append(u).Where(id => id != null).Distinct().ToList();

        ViewData.Model = activity;
        ViewData["images"] = images;
        ViewData["galleries"] = await AdminLookups.GetGalleriesAsync(images.Values);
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

    // GET: /admin/favourites/photos?u=userid&p=2&n=100
    // the photos a person has saved to their favourites right now, newest saved first
    public async Task<ActionResult> Photos(string u, int p = 1, int? n = null)
    {
        var user = await Server.Instance.Users.GetUserAsync(u);
        if (user == null)
            return NotFound();

        var pageSize = Helpers.GetAdminPageSize(n);
        var images = await Server.Instance.Favourites.GetFavouriteImagesAsync(user.Id, FavouriteSortBy.DateSaved, p, pageSize);
        ViewData.Model = images;
        ViewData["user"] = user;
        ViewData["galleries"] = await AdminLookups.GetGalleriesAsync(images.Results);
        ViewData["pageSize"] = pageSize;
        return View();
    }
}
