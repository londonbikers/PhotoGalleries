using LB.PhotoGalleries.Models.Enums;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Collections.Generic;

namespace LB.PhotoGalleries.Models;

/// <summary>
/// A tag being renamed or deleted across every photo that has it. The photos are changed in the background, and this keeps
/// track of how far that's got. Renames are kept for good: they're also what turns the old name into the new one on photos
/// uploaded later, and redirects the old tag's page.
/// </summary>
public class TagChange
{
    /// <summary>
    /// Changes all go in one partition as there aren't many of them.
    /// </summary>
    public const string ChangesPartitionKey = "Default";

    [JsonProperty("id")]
    public string Id { get; set; }

    public string PartitionKey { get; set; } = ChangesPartitionKey;

    [JsonConverter(typeof(StringEnumConverter))]
    public TagChangeAction Action { get; set; }

    [JsonConverter(typeof(StringEnumConverter))]
    public TagChangeStatus Status { get; set; }

    public string From { get; set; }

    /// <summary>
    /// What the tag becomes. Usually one tag, but some old names stand for two, e.g. a team and its make. Empty for a delete.
    /// </summary>
    public List<string> To { get; set; } = [];

    /// <summary>
    /// How many photos had the tag when the change started.
    /// </summary>
    public int? TotalPhotos { get; set; }

    public int ChangedPhotos { get; set; }
    public DateTime Requested { get; set; }
    public string RequestedByUserId { get; set; }
    public DateTime? Finished { get; set; }
}

/// <summary>
/// The tags some photos had just before a tag change changed them, so a mistake can be put right.
/// </summary>
public class TagChangePhotos
{
    [JsonProperty("id")]
    public string Id { get; set; }

    /// <summary>
    /// The id of the tag change.
    /// </summary>
    public string PartitionKey { get; set; }

    public List<TagChangePhoto> Photos { get; set; } = [];
}

public class TagChangePhoto
{
    [JsonProperty("id")]
    public string Id { get; set; }

    public string GalleryId { get; set; }
    public List<string> Tags { get; set; } = [];

    /// <summary>
    /// The version of the photo that was read, so a change made since isn't overwritten.
    /// </summary>
    [JsonProperty("_etag")]
    public string ETag { get; set; }
}
