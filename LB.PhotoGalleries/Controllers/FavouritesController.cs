using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Controllers;

[Authorize]
public class FavouritesController : Controller
{
    private const int PageSize = 21;

    // GET: /favourites?s=taken&p=2
    /// <param name="s">"taken" to sort by when the photos were taken, otherwise by when they were saved.</param>
    /// <param name="p">The page number.</param>
    public async Task<IActionResult> Index(string s = null, int p = 1)
    {
        var sortBy = s == "taken" ? FavouriteSortBy.DateTaken : FavouriteSortBy.DateSaved;
        ViewData["sortBy"] = sortBy;
        ViewData.Model = await Server.Instance.Favourites.GetFavouriteImagesAsync(Helpers.GetUserId(User), sortBy, p, PageSize);
        return View();
    }
}
