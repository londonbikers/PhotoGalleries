namespace LB.PhotoGalleries.Models;

/// <summary>
/// Just enough of an Image to show and link to it from a list, i.e. the most viewed photos on the homepage.
/// </summary>
public class ImageSummary
{
    public string Id { get; set; }
    public string GalleryId { get; set; }
    public string GalleryCategoryId { get; set; }
    public string Name { get; set; }
    public long Views { get; set; }
    public ImageFiles Files { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }

    /// <summary>
    /// Wide enough to fill the homepage hero without looking soft or being cropped to a sliver.
    /// </summary>
    public bool IsLandscape => Width.HasValue && Height.HasValue && Width >= 1600 && Width > Height * 1.2;
}
