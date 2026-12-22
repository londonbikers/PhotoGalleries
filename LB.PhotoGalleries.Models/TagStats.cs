using System;
using System.Collections.Generic;
using System.Linq;

namespace LB.PhotoGalleries.Models;

/// <summary>
/// How many photos have each tag, and which galleries have photos without any, at the time they were counted.
/// </summary>
public class TagStats
{
    /// <summary>
    /// When the photos were counted (UTC).
    /// </summary>
    public DateTime Counted { get; init; }

    /// <summary>
    /// Every tag in use, most-used first.
    /// </summary>
    public List<TagCount> Tags { get; init; } = [];

    /// <summary>
    /// The galleries that have photos without tags, those with the most first.
    /// </summary>
    public List<UntaggedGallery> UntaggedGalleries { get; init; } = [];

    public int TotalPhotos { get; init; }

    public int UntaggedPhotos => UntaggedGalleries.Sum(g => g.UntaggedPhotos);

    public int TagsUsedOnce => Tags.Count(t => t.Photos == 1);
}

/// <summary>
/// How many photos have a tag.
/// </summary>
public class TagCount
{
    public string Tag { get; set; }
    public int Photos { get; set; }
}

/// <summary>
/// A gallery that has photos without tags.
/// </summary>
public class UntaggedGallery
{
    public string GalleryId { get; set; }

    /// <summary>
    /// Null if the gallery has been deleted but its photos haven't.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Null if the gallery has been deleted but its photos haven't.
    /// </summary>
    public string Name { get; set; }

    public DateTime? Created { get; set; }
    public int UntaggedPhotos { get; set; }
    public int TotalPhotos { get; set; }
}
