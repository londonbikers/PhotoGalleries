using LB.PhotoGalleries.Models.Enums;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;

namespace LB.PhotoGalleries.Models;

/// <summary>
/// A record of a user saving a photo to their favourites, or removing one. Favourites themselves are deleted when they're
/// removed, so this is the only place a removal is remembered. Partitioned by user, like favourites.
/// </summary>
public class FavouriteActivity
{
    [JsonProperty("id")]
    public string Id { get; set; }

    /// <summary>
    /// The user who saved or removed the photo. Also the partition key.
    /// </summary>
    public string UserId { get; set; }

    public string ImageId { get; set; }

    /// <summary>
    /// The gallery the photo is in, which is the image's partition key, needed to read the image.
    /// </summary>
    public string GalleryId { get; set; }

    /// <summary>
    /// Stored as text, so it reads clearly in the database and can be filtered on by name.
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public FavouriteAction Action { get; set; }

    public DateTime Created { get; set; }
}
