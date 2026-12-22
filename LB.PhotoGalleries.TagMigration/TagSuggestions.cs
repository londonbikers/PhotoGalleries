using LB.PhotoGalleries.Shared;

namespace LB.PhotoGalleries.TagMigration;

/// <summary>
/// The tags to add to each photo, found in its title. Read from the photos file tools/tag-suggest/suggest_tags.py makes.
/// </summary>
public class TagSuggestions
{
    // image id -> tags to add
    private readonly Dictionary<string, List<string>> _byImage;

    public TagSuggestions(Dictionary<string, List<string>> byImage)
    {
        _byImage = byImage;
    }

    /// <summary>
    /// How many photos have suggestions.
    /// </summary>
    public int Count => _byImage.Count;

    /// <summary>
    /// Loads the photos CSV. Its columns: id, gallery id, title, tags now, suggested (tags joined by "|").
    /// </summary>
    public static TagSuggestions Load(string path)
    {
        var rows = TagMapping.ParseCsv(File.ReadAllText(path)).ToList();
        if (rows.Count == 0 || !rows[0].SequenceEqual(["id", "gallery id", "title", "tags now", "suggested"]))
            throw new InvalidDataException($"{path} isn't a tag suggestions photos file: expected columns id, gallery id, title, tags now, suggested.");

        return new TagSuggestions(rows.Skip(1).ToDictionary(r => r[0], r => r[4].Split('|', StringSplitOptions.RemoveEmptyEntries).ToList()));
    }

    /// <summary>
    /// Returns what a photo's tags become: its own, with old names replaced using the site's alias table, then the
    /// suggested ones it lacks. Never drops a tag.
    /// </summary>
    public List<string> AddTo(string imageId, IEnumerable<string> tags)
    {
        var result = new List<string>();
        foreach (var tag in tags.Concat(_byImage.GetValueOrDefault(imageId) ?? []))
            PhotoTags.Add(result, tag);

        return result;
    }
}
