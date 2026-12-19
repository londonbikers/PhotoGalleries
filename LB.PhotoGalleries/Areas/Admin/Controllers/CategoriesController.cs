using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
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
    public class CategoriesController : Controller
    {
        // GET: /admin/categories?d=desc
        // sorted by name, a to z unless d is "desc"
        public ActionResult Index(string d)
        {
            var descending = d == "desc";
            var categories = Server.Instance.Categories.Categories;
            ViewData.Model = descending
                ? categories.OrderByDescending(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList()
                : categories.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            ViewData["descending"] = descending;
            return View();
        }

        // GET: /admin/categories/create
        public ActionResult Create()
        {
            return View();
        }

        // POST: /admin/categories/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(Category category)
        {
            try
            {
                await Server.Instance.Categories.CreateOrUpdateCategoryAsync(category);
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ViewData["error"] = ex.Message;
                return View();
            }
        }

        // GET: /admin/categories/edit/5
        public ActionResult Edit(string id)
        {
            ViewData.Model = Server.Instance.Categories.Categories.SingleOrDefault(q => q.Id.Equals(id));
            if (ViewData.Model == null)
                ViewData["error"] = "No category found with that id, sorry.";

            return View();
        }

        // POST: /admin/categories/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(string id, Category category)
        {
            try
            {
                await Server.Instance.Categories.CreateOrUpdateCategoryAsync(category);
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ViewData["error"] = ex.Message;
                return View();
            }
        }

        // GET: /admin/categories/delete/5
        public async Task<ActionResult> Delete(string id)
        {
            var category = Server.Instance.Categories.Categories.SingleOrDefault(q => q.Id.Equals(id));
            if (category == null)
            {
                ViewData["error"] = "No category found with that id, sorry.";
            }
            else
            {
                var galleryCount = await Server.Instance.Categories.GetCategoryGalleryCountAsync(category);
                ViewData.Model = category;
                ViewData["galleryCount"] = galleryCount;
            }
            
            return View();
        }

        // POST: /admin/categories/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(string id, IFormCollection collection)
        {
            try
            {
                var category = Server.Instance.Categories.Categories.SingleOrDefault(q => q.Id.Equals(id));
                if (category == null)
                {
                    ViewData["error"] = "No category found with that id, sorry.";
                    return View();
                }

                var galleryCount = await Server.Instance.Categories.GetCategoryGalleryCountAsync(category);
                if (galleryCount > 0)
                {
                    ViewData["error"] = "Category is not empty of galleries. Cannot delete.";
                    return View();
                }

                await Server.Instance.Categories.DeleteCategoryAsync(category);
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
