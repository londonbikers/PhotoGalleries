using LB.PhotoGalleries.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Controllers.Api;

/// <summary>
/// Saves photos to, and removes them from, the signed-in user's favourites.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize]
public class FavouritesController : ControllerBase
{
    [HttpPost("/api/favourites")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> AddFavourite(string galleryId, string imageId)
    {
        var image = await Server.Instance.Images.GetImageAsync(galleryId, imageId);
        if (image == null)
            return NotFound("Image not found");

        await Server.Instance.Favourites.AddFavouriteAsync(Helpers.GetUserId(User), image);
        return NoContent();
    }

    [HttpDelete("/api/favourites")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> RemoveFavourite(string imageId)
    {
        if (string.IsNullOrEmpty(imageId))
            return BadRequest("imageId missing");

        await Server.Instance.Favourites.RemoveFavouriteAsync(Helpers.GetUserId(User), imageId);
        return NoContent();
    }
}
