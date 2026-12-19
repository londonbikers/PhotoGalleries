using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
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

        private readonly IConfiguration _configuration;

        public UsersController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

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
            ViewData["undeletableUserIds"] = users.Results.Where(u => GetCannotDeleteReason(u) != null).Select(u => u.Id).ToHashSet();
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
            ViewData["canDelete"] = GetCannotDeleteReason(user) == null;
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
            var user = await Server.Instance.Users.GetUserAsync(id);
            if (user == null)
                return NotFound();

            return await DeleteViewAsync(user);
        }

        // POST: /admin/users/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(string id, IFormCollection collection)
        {
            var user = await Server.Instance.Users.GetUserAsync(id);
            if (user == null)
                return NotFound();

            // the page explains why some accounts can't be deleted and offers no delete button, but a posted form gets the same answer
            if (GetCannotDeleteReason(user) != null)
                return await DeleteViewAsync(user);

            try
            {
                await Server.Instance.Users.DeleteUserAsync(user);
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                return await DeleteViewAsync(user, ex.Message);
            }
        }

        /// <summary>
        /// Why the user can't be deleted, or null if they can. Admins can't delete themselves, or anyone listed in the
        /// Authentication:ProtectedUserIds setting, e.g. the site owner. Compared by id, as names aren't unique and can change at the identity provider.
        /// </summary>
        private string GetCannotDeleteReason(User user)
        {
            if (user.Id == Helpers.GetUserId(User))
                return "You cannot delete your own account.";

            if (GetProtectedUserIds().Contains(user.Id))
                return "This account is protected and cannot be deleted.";

            return null;
        }

        /// <summary>
        /// The ids of users that can't be deleted, from the Authentication:ProtectedUserIds setting. Read each time, so a change to the setting applies straight away.
        /// </summary>
        private HashSet<string> GetProtectedUserIds()
        {
            var ids = _configuration.GetSection("Authentication:ProtectedUserIds").Get<string[]>() ?? [];
            return ids.Where(id => id.HasValue()).Select(id => id.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The delete confirmation page, with everything it shows, and an error if a delete just failed.
        /// </summary>
        private async Task<ActionResult> DeleteViewAsync(User user, string error = null)
        {
            ViewData.Model = user;
            ViewData["cannotDeleteReason"] = GetCannotDeleteReason(user);
            ViewData["galleriesCount"] = await Server.Instance.Users.GetUserGalleryCountAsync(user);
            ViewData["commentsCount"] = await Server.Instance.Users.GetUserCommentCountAsync(user);
            ViewData["error"] = error;
            return View(nameof(Delete));
        }
    }
}
