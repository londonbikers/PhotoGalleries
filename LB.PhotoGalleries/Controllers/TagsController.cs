using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Shared;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Controllers;

public class TagsController : Controller
{
    // GET: /t/motogp?p=1&s=datecreated&r=forever
    public async Task<ActionResult> Details(string tag, int p = 1, string s = "", string r = "")
    {
        tag = Helpers.DecodeSlashes(tag);

        // an old tag name, e.g. "british superbikes", moves permanently to the tag it became, e.g. "bsb". when a tag was
        // split, it moves to the first of its new tags. a team name that became itself plus its make stays put.
        var normalised = PhotoTags.Normalise(tag);
        var current = PhotoTags.TryGetAlias(normalised, out var aliasTags) ? aliasTags[0] : normalised;
        if (current != tag)
        {
            // a rename can be changed back, so browsers mustn't remember where it went
            Response.Headers.CacheControl = "no-cache";
            return RedirectPermanent(Url.Action("Details", new { tag = current }) + Request.QueryString);
        }

        Enum.TryParse(s, true, out QuerySortBy querySortBy);
        Enum.TryParse(r, true, out QueryRange queryRange);

        ViewData.Model = await Server.Instance.Images.GetImagesForTagAsync(tag, p, 21, querySortBy: querySortBy, queryRange: queryRange);

        ViewData["tag"] = tag;
        return View();
    }
}
