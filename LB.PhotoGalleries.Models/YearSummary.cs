namespace LB.PhotoGalleries.Models;

/// <summary>
/// How many active galleries were published in a year, and one to use as its cover.
/// </summary>
public class YearSummary
{
    public int Year { get; set; }
    public int GalleryCount { get; set; }
    public Gallery Cover { get; set; }
}
