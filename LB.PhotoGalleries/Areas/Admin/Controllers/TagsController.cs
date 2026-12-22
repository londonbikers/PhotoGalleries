using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Application.Servers;
using LB.PhotoGalleries.Models;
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
    private const int LatestChangesCount = 5;

    // GET: /admin/tags?q=honda&once=true&s=name&d=desc&p=2&n=100
    // every tag in use and how many photos have it
    public async Task<ActionResult> Index(string q, string s, string d, bool once = false, int p = 1, int? n = null)
    {
        var sortBy = Enum.TryParse<TagSortBy>(s, true, out var parsedSortBy) && Enum.IsDefined(parsedSortBy) ? parsedSortBy : TagSortBy.Photos;
        var descending = d.HasValue() ? d == "desc" : DefaultsToDescending(sortBy);
        var pageSize = Helpers.GetAdminPageSize(n);

        ViewData.Model = await Server.Instance.Tags.GetTagsAsync(q, once, sortBy, descending, p, pageSize);
        ViewData["stats"] = await Server.Instance.Tags.GetStatsAsync();
        ViewData["changes"] = await Server.Instance.TagChanges.GetLatestChangesAsync(LatestChangesCount);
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

    // GET: /admin/tags/rename?tag=hond
    public async Task<ActionResult> Rename(string tag, string returnUrl)
    {
        if (!tag.HasValue())
            return RedirectToAction(nameof(Index));

        return await RenameViewAsync(tag, null, returnUrl);
    }

    // POST: /admin/tags/rename
    // renames a tag, or merges it if the new name is already in use, which has to be confirmed
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Rename(string tag, string newName, string confirmedMerge, string returnUrl)
    {
        if (!tag.HasValue())
            return RedirectToAction(nameof(Index));

        var newTags = TagChangeServer.GetNewTags(tag, newName);
        if (newTags == null)
        {
            ViewData["error"] = newName.HasValue() && newName.Contains(',') ? "A tag can't have a comma in it." : "Please enter a different name.";
            return await RenameViewAsync(tag, newName, returnUrl);
        }

        // confirming only counts for the name that was shown
        var merge = string.Join(", ", newTags);
        if (confirmedMerge != merge)
        {
            var counts = await Task.WhenAll(newTags.Select(Server.Instance.TagChanges.GetPhotoCountAsync));
            if (counts.Any(c => c > 0) || newTags.Count > 1)
            {
                ViewData["merge"] = merge;
                ViewData["mergeCounts"] = newTags.Zip(counts).ToList();
                return await RenameViewAsync(tag, newName, returnUrl);
            }
        }

        await Server.Instance.TagChanges.RenameAsync(tag, newName, Helpers.GetUserId(User));
        return RedirectToList(returnUrl);
    }

    // GET: /admin/tags/delete?tag=hond
    public async Task<ActionResult> Delete(string tag, string returnUrl)
    {
        if (!tag.HasValue())
            return RedirectToAction(nameof(Index));

        ViewData.Model = await GetTagCountAsync(tag);
        ViewData["returnUrl"] = returnUrl;
        return View();
    }

    // POST: /admin/tags/delete
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> DeleteConfirmed(string tag, string returnUrl)
    {
        if (!tag.HasValue())
            return RedirectToAction(nameof(Index));

        await Server.Instance.TagChanges.DeleteAsync(tag, Helpers.GetUserId(User));
        return RedirectToList(returnUrl);
    }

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

    private async Task<ActionResult> RenameViewAsync(string tag, string newName, string returnUrl)
    {
        ViewData.Model = await GetTagCountAsync(tag);
        ViewData["newName"] = newName;
        ViewData["returnUrl"] = returnUrl;
        ViewData["stats"] = await Server.Instance.Tags.GetStatsAsync();
        return View("Rename");
    }

    private static async Task<TagCount> GetTagCountAsync(string tag)
    {
        return new TagCount { Tag = PhotoTags.Normalise(tag), Photos = await Server.Instance.TagChanges.GetPhotoCountAsync(tag) };
    }

    /// <summary>
    /// Goes back to the tags list as it was, i.e. with the same search and page.
    /// </summary>
    private ActionResult RedirectToList(string returnUrl) => Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
}
