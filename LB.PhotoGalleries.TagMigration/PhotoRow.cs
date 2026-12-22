using LB.PhotoGalleries.Shared;
using Newtonsoft.Json.Linq;

namespace LB.PhotoGalleries.TagMigration;

/// <summary>
/// The parts of an image document the migration reads.
/// </summary>
public record PhotoRow(string Id, string GalleryId, List<string>? Tags, bool HasTagsCsv, string? TagsCsv, string? ETag)
{
    public static PhotoRow From(JObject document)
    {
        var tags = document["Tags"] is JArray array ? array.Select(t => t.Value<string>() ?? "").ToList() : null;
        return new PhotoRow(
            document.Value<string>("id")!,
            document.Value<string>("GalleryId")!,
            tags,
            document.ContainsKey("TagsCsv"),
            document["TagsCsv"]?.Type == JTokenType.String ? document.Value<string>("TagsCsv") : null,
            document.Value<string>("_etag"));
    }

    /// <summary>
    /// The photo's tags now: its Tags list once it has one, otherwise the old TagsCsv string (as the site reads it).
    /// </summary>
    public List<string> CurrentTags => Tags is { Count: > 0 } ? Tags : PhotoTags.FromCsv(TagsCsv);

    /// <summary>
    /// Works out the photo's new tags, and whether the document needs writing: when its tags change, or it still has
    /// the old TagsCsv property. A photo already migrated with the same mapping needs nothing, so a rerun is safe.
    /// </summary>
    public (List<string> After, bool NeedsWrite) Plan(TagMapping mapping)
    {
        var after = mapping.Map(CurrentTags);
        var needsWrite = HasTagsCsv || Tags == null || !Tags.SequenceEqual(after);
        return (after, needsWrite);
    }

    /// <summary>
    /// Works out the photo's tags with the suggested ones added, and whether they change. Rerunning is safe.
    /// Many photos without tags still have an empty TagsCsv property: it does no harm, so it isn't worth a write.
    /// </summary>
    public (List<string> After, bool NeedsWrite) Plan(TagSuggestions suggestions)
    {
        var after = suggestions.AddTo(Id, CurrentTags);
        return (after, !string.IsNullOrWhiteSpace(TagsCsv) || !CurrentTags.SequenceEqual(after));
    }
}
