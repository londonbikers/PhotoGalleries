namespace LB.PhotoGalleries.Models;

/// <summary>
/// How many users have saved a photo to their favourites.
/// </summary>
public class FavouriteCount
{
    public string ImageId { get; set; }

    /// <summary>
    /// The gallery the photo is in, which is the image's partition key, needed to read the image.
    /// </summary>
    public string GalleryId { get; set; }

    public int Count { get; set; }
}
