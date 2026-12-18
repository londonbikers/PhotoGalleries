using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Controllers;

public class ImagesController : Controller
{
    #region members
    private readonly IConfiguration _configuration;
    #endregion

    #region constructors
    public ImagesController(IConfiguration configuration)
    {
        _configuration = configuration;
    }
    #endregion

    // GET: /gi/{galleryId}/{imageId}/{name}
    public async Task<ActionResult> Details(string galleryId, string imageId, string name)
    {
        var image = await Server.Instance.Images.GetImageAsync(galleryId, imageId);
        if (image == null)
            return RedirectToActionPermanent("Index", "Home");

        // the name is only there for readability, so send any other name to the canonical url to avoid duplicate pages
        var canonicalPath = Url.Action("Details", "Images", new { galleryId = image.GalleryId, imageId = image.Id, name = Helpers.EncodeParamForUrl(image.Name) });
        if (!Helpers.IsCanonicalUrlName(name, image.Name))
            return RedirectPermanent(canonicalPath + Request.QueryString);

        var canonicalUrl = Helpers.GetAbsoluteUrl(_configuration, canonicalPath);
        ViewData["canonicalUrl"] = canonicalUrl;
        ViewData.Model = image;
        ViewData["gallery"] = await Server.Instance.Galleries.GetGalleryAsync(image.GalleryCategoryId, galleryId);
        ViewData["category"] = Server.Instance.Categories.Categories.Single(c => c.Id == image.GalleryCategoryId);

        if (User.Identity is { IsAuthenticated: true })
        {
            ViewData["user"] = await Server.Instance.Users.GetUserAsync(Helpers.GetUserId(User));
            ViewData["isFavourite"] = await Server.Instance.Favourites.IsFavouriteAsync(Helpers.GetUserId(User), image.Id);
        }

        ViewData["favouriteCount"] = await Server.Instance.Favourites.GetFavouriteCountAsync(image.Id);

        // work out the previous image in the gallery for navigation purposes
        ViewData["previousImage"] = await Server.Instance.Images.GetPreviousImageInGalleryAsync(image);
        ViewData["nextImage"] = await Server.Instance.Images.GetNextImageInGalleryAsync(image);

        // record the image view if the user hasn't viewed the image before in their current session
        var viewedImages = HttpContext.Session.Get<List<string>>("viewedImages") ?? new List<string>();
        if (!viewedImages.Contains(image.Id))
        {
            // show the count including this view
            image.Views = await Server.Instance.Images.IncreaseImageViewsAsync(galleryId, imageId);
            viewedImages.Add(image.Id);
            HttpContext.Session.Set("viewedImages", viewedImages);
        }

        // build the open-graph model to enable great presentation when pages are indexed/shared
        var openGraphModel = new OpenGraphModel {Title = image.Name, Url = canonicalUrl};

        if (!string.IsNullOrEmpty(image.Caption))
            openGraphModel.Description = Helpers.GetFirstParagraph(image.Caption);

        var openGraphImage = new OpenGraphModel.OpenGraphImageModel { Url = $"{_configuration["BaseUrl"]}diog/{image.Files.OriginalId}" };

        if (image.Metadata.Width.HasValue && image.Metadata.Height.HasValue)
        {
            int width;
            int height;

            if (image.Metadata.Width > image.Metadata.Height)
            {
                width = 1200;
                var dHeight = (decimal)image.Metadata.Height / ((decimal)image.Metadata.Width / (decimal)1200);
                height = (int)Math.Round(dHeight);
            }
            else
            {
                height = 1200;
                var dWidth = (decimal)image.Metadata.Width / ((decimal)image.Metadata.Height / (decimal)1200);
                width = (int)Math.Round(dWidth);
            }

            openGraphImage.Width = width;
            openGraphImage.Height = height;
            openGraphImage.ContentType = OpenGraphModel.OpenGraphImageContentTypes.Jpeg;
        }

        openGraphModel.Images.Add(openGraphImage);
        ViewData["openGraphModel"] = openGraphModel;
        return View();
    }
}