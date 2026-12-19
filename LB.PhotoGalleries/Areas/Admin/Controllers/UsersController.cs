using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Administrator")]
    public class UsersController : Controller
    {
        // how many of a person's latest comments and favourites activity their page shows
        private const int LatestItemsCount = 5;

        // GET: /admin/users?q=search&s=name&d=asc&p=2&n=100
        public async Task<ActionResult> Index(string q, string s, string d, int p = 1, int? n = null)
        {
            var sortBy = Enum.TryParse<UserSortBy>(s, true, out var parsedSortBy) && Enum.IsDefined(parsedSortBy) ? parsedSortBy : UserSortBy.Created;

            var descending = d.HasValue() ? d == "desc" : DefaultsToDescending(sortBy);

            var pageSize = Helpers.GetAdminPageSize(n);
            var users = await Server.Instance.Users.GetUsersAsync(q, sortBy, descending, p, pageSize);
            ViewData.Model = users;
            ViewData["commentCounts"] = await Server.Instance.Users.GetUserCommentCountsAsync(users.Results.Select(u => u.Id).ToList());
            ViewData["searchString"] = q;
            ViewData["sortBy"] = sortBy;
            ViewData["descending"] = descending;
            ViewData["pageSize"] = pageSize;
            return View();
        }

        /// <summary>
        /// Dates and counts read best largest first, names and emails A-Z.
        /// </summary>
        public static bool DefaultsToDescending(UserSortBy sortBy) => sortBy is UserSortBy.Created or UserSortBy.Comments;

        // GET: /admin/users/details/5
        public async Task<ActionResult> Details(string id)
        {
            var user = await Server.Instance.Users.GetUserAsync(id);
            if (user == null)
                return NotFound();

            var galleriesTask = Server.Instance.Users.GetUserGalleryCountAsync(user);
            var commentsTask = Server.Instance.Users.GetUserCommentCountAsync(user);
            var favouritesTask = Server.Instance.Favourites.GetUserFavouriteCountAsync(user.Id);
            var latestCommentsTask = Server.Instance.Comments.GetCommentsAsync(null, user.Id, 1, LatestItemsCount);
            var latestActivityTask = Server.Instance.Favourites.GetActivityAsync(null, user.Id, 1, LatestItemsCount);
            await Task.WhenAll(galleriesTask, commentsTask, favouritesTask, latestCommentsTask, latestActivityTask);

            var latestActivity = latestActivityTask.Result.Results;
            ViewData.Model = user;
            ViewData["galleriesCount"] = galleriesTask.Result;
            ViewData["commentsCount"] = commentsTask.Result;
            ViewData["favouritesCount"] = favouritesTask.Result;
            ViewData["latestComments"] = latestCommentsTask.Result.Results;
            ViewData["latestActivity"] = latestActivity;
            ViewData["activityImages"] = await AdminLookups.GetImagesAsync(latestActivity.Select(a => (a.GalleryId, a.ImageId)));
            return View();
        }

        // POST: /admin/users/removepicture/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemovePicture(string id)
        {
            var user = await Server.Instance.Users.GetUserAsync(id);
            if (user == null)
                return NotFound();

            await Server.Instance.Users.RemoveUserPictureAsync(user);
            TempData["message"] = "Picture removed.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // GET: /admin/users/delete/5
        public async Task<ActionResult> Delete(string id)
        {
            var loggedInUserId = Helpers.GetUserId(User);
            var user = await Server.Instance.Users.GetUserAsync(id);
            ViewData.Model = user;
            ViewData["ownAccount"] = loggedInUserId == user.Id;
            ViewData["galleriesCount"] = await Server.Instance.Users.GetUserGalleryCountAsync(user);
            ViewData["commentsCount"] = await Server.Instance.Users.GetUserCommentCountAsync(user);
            return View();
        }

        // POST: /admin/users/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(string id, IFormCollection collection)
        {
            try
            {
                var user = await Server.Instance.Users.GetUserAsync(id);
                if (user.Name == User.Identity.Name)
                    throw new InvalidOperationException("You cannot delete your own account.");

                await Server.Instance.Users.DeleteUserAsync(user);
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ViewData["error"] = ex.Message;
                return View();
            }
        }
    }
}
