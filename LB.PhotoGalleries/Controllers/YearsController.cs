using LB.PhotoGalleries.Application;
using Microsoft.AspNetCore.Mvc;
using System.Linq;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Controllers;

public class YearsController : Controller
{
    // GET: /y/2009
    public async Task<ActionResult> Details(int year)
    {
        var galleries = await Server.Instance.Homepage.GetActiveGalleriesAsync();
        var years = galleries.Select(g => g.Created.Year).Distinct().OrderBy(y => y).ToList();
        if (!years.Contains(year))
            return RedirectToAction("Index", "Home");

        ViewData["Year"] = year;
        ViewData["Years"] = years;
        ViewData.Model = galleries.Where(g => g.Created.Year == year).OrderBy(g => g.Created).ToList();
        return View();
    }
}
