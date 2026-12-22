using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Administrator")]
public class TagsController : Controller
{
    // GET: /admin/tags?q=honda&once=true&s=name&d=desc&p=2&n=100
    // every tag in use and how many photos have it
    public async Task<ActionResult> Index(string q, string s, string d, bool once = false, int p = 1, int? n = null)
    {
        var sortBy = Enum.TryParse<TagSortBy>(s, true, out var parsedSortBy) && Enum.IsDefined(parsedSortBy) ? parsedSortBy : TagSortBy.Photos;
        var descending = d.HasValue() ? d == "desc" : DefaultsToDescending(sortBy);
        var pageSize = Helpers.GetAdminPageSize(n);

        ViewData.Model = await Server.Instance.Tags.GetTagsAsync(q, once, sortBy, descending, p, pageSize);
        ViewData["stats"] = await Server.Instance.Tags.GetStatsAsync();
        ViewData["searchString"] = q;
        ViewData["once"] = once;
        ViewData["sortBy"] = sortBy;
        ViewData["descending"] = descending;
        ViewData["pageSize"] = pageSize;
        return View();
    }

    /// <summary>
    /// The most-used tags read best first, names A-Z.
    /// </summary>
    public static bool DefaultsToDescending(TagSortBy sortBy) => sortBy == TagSortBy.Photos;

    // GET: /admin/tags/untagged?p=2&n=100
    // the galleries that have photos without tags
    public async Task<ActionResult> Untagged(int p = 1, int? n = null)
    {
        var pageSize = Helpers.GetAdminPageSize(n);
        ViewData.Model = await Server.Instance.Tags.GetUntaggedGalleriesAsync(p, pageSize);
        ViewData["stats"] = await Server.Instance.Tags.GetStatsAsync();
        ViewData["pageSize"] = pageSize;
        return View();
    }

    // GET: /admin/tags/untaggedphotos?g=galleryid&p=2&n=100
    // the photos without tags in one gallery
    public async Task<ActionResult> UntaggedPhotos(string g, int p = 1, int? n = null)
    {
        if (!g.HasValue())
            return RedirectToAction(nameof(Untagged));

        var pageSize = Helpers.GetAdminPageSize(n);
        var images = await Server.Instance.Tags.GetUntaggedImagesAsync(g, p, pageSize);
        ViewData.Model = images;
        ViewData["gallery"] = (await AdminLookups.GetGalleriesAsync(images.Results)).Values.FirstOrDefault();
        ViewData["galleryId"] = g;
        ViewData["pageSize"] = pageSize;
        return View();
    }

    // POST: /admin/tags/recount
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Recount(bool untagged = false)
    {
        await Server.Instance.Tags.GetStatsAsync(refresh: true);
        return RedirectToAction(untagged ? nameof(Untagged) : nameof(Index));
    }
}
