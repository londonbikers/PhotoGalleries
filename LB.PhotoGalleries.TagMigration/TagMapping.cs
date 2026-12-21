using LB.PhotoGalleries.Shared;
using System.Text;

namespace LB.PhotoGalleries.TagMigration;

/// <summary>
/// The tag clean-up mapping: what each existing tag becomes. Read from tools/tag-cleanup/tag-cleanup-mapping.csv.
/// </summary>
public class TagMapping
{
    // tag -> what it becomes. Kept tags have no entry; dropped tags map to an empty list.
    private readonly Dictionary<string, List<string>> _map;

    public TagMapping(Dictionary<string, List<string>> map)
    {
        _map = map;
    }

    /// <summary>
    /// How many tags the mapping changes (renames, splits and drops).
    /// </summary>
    public int Count => _map.Count;

    /// <summary>
    /// Loads the mapping CSV. Its columns: tag, photos, action (keep, rename, split or drop), becomes (tags joined by
    /// " | "), rules.
    /// </summary>
    public static TagMapping Load(string path)
    {
        var map = new Dictionary<string, List<string>>();
        var rows = ParseCsv(File.ReadAllText(path)).ToList();
        if (rows.Count == 0 || rows[0].Count < 4 || rows[0][0] != "tag" || rows[0][2] != "action" || rows[0][3] != "becomes")
            throw new InvalidDataException($"{path} isn't a tag clean-up mapping: expected columns tag, photos, action, becomes, rules.");

        foreach (var row in rows.Skip(1).Where(r => r.Count >= 4))
        {
            var tag = PhotoTags.Normalise(row[0]);
            if (tag == null || row[2] == "keep")
                continue;

            map[tag] = row[3].Split(" | ", StringSplitOptions.RemoveEmptyEntries).Select(PhotoTags.Normalise).OfType<string>().ToList();
        }

        return new TagMapping(map);
    }

    /// <summary>
    /// Returns what a photo's tags become: each tag tidied and mapped, in order, without duplicates. Tags the mapping
    /// doesn't know, e.g. ones added since it was made, are only tidied.
    /// </summary>
    public List<string> Map(IEnumerable<string> tags)
    {
        var result = new List<string>();
        foreach (var tag in tags)
        {
            var normalised = PhotoTags.Normalise(tag);
            if (normalised == null)
                continue;

            foreach (var current in _map.TryGetValue(normalised, out var mapped) ? mapped : [normalised])
                if (!result.Contains(current))
                    result.Add(current);
        }

        return result;
    }

    /// <summary>
    /// Parses CSV as Python's csv module writes it: fields containing commas, quotes or newlines are quoted, and quotes
    /// inside them are doubled.
    /// </summary>
    public static IEnumerable<List<string>> ParseCsv(string text)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                    quoted = false;
                else
                    field.Append(c);
            }
            else if (c == '"')
                quoted = true;
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                row.Add(field.ToString());
                field.Clear();
                yield return row;
                row = [];
            }
            else
                field.Append(c);
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            yield return row;
        }
    }
}
