using System.Collections.Generic;

namespace LB.PhotoGalleries.Models;

/// <summary>
/// What the homepage shows. The photos are picked at random on each visit from hourly-cached lists.
/// </summary>
public class HomeIndexModel
{
    /// <summary>
    /// Landscape photos from the most viewed, in a random order. The first is shown, Show me another steps through the rest.
    /// </summary>
    public List<ImageSummary> HeroImages { get; set; } = [];

    /// <summary>
    /// Galleries published on or near today's date in past years, one per year.
    /// </summary>
    public List<Gallery> OnThisDay { get; set; } = [];

    /// <summary>
    /// How many days either side of today the On this day galleries are from, 0 meaning today's date exactly.
    /// </summary>
    public int OnThisDayWindowDays { get; set; }

    public List<ImageSummary> PopularImages { get; set; } = [];
    public List<YearSummary> Years { get; set; } = [];
    public PagedResultSet<Gallery> FeaturedGalleries { get; set; } = new();

    /// <summary>
    /// The galleries the photos above belong to, keyed by gallery id, so photos can be captioned with and linked to their gallery.
    /// </summary>
    public Dictionary<string, Gallery> Galleries { get; set; } = [];
}
