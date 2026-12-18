using Newtonsoft.Json;
using System;

namespace LB.PhotoGalleries.Models;

/// <summary>
/// A photo a user has saved to their favourites. There's one per photo, partitioned by user, so saving or removing one is
/// a single write, and a user's favourites are listed from their own partition.
/// </summary>
public class Favourite
{
    /// <summary>
    /// The id of the saved image, so a user can only save a photo once.
    /// </summary>
    [JsonProperty("id")]
    public string Id { get; set; }

    /// <summary>
    /// The user who saved the photo. Also the partition key.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// The gallery the photo is in, which is the image's partition key, needed to read the image.
    /// </summary>
    public string GalleryId { get; set; }

    /// <summary>
    /// When the user saved the photo.
    /// </summary>
    public DateTime Added { get; set; }

    /// <summary>
    /// When the photo was taken, or uploaded when the camera didn't record it, so favourites can be sorted by date taken
    /// without reading every image.
    /// </summary>
    public DateTime Taken { get; set; }
}
