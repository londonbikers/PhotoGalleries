using LB.PhotoGalleries.TagMigration;
using Newtonsoft.Json.Linq;

namespace LB.PhotoGalleries.Tests;

public class TagMigrationTests
{
    private static readonly TagMapping Mapping = new(new Dictionary<string, List<string>>
    {
        ["british superbikes"] = ["bsb"],
        ["2011"] = [],
        ["mce british superbikes"] = ["mce insurance", "bsb"],
        ["rapid solicitors kawasaki"] = ["rapid solicitors kawasaki", "kawasaki"]
    });

    private static string MappingCsvPath
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "LB.PhotoGalleries.sln")))
                    return Path.Combine(dir.FullName, "tools", "tag-cleanup", "tag-cleanup-mapping.csv");
            throw new InvalidOperationException("Couldn't find the repository root.");
        }
    }

    [Fact]
    public void Map_RenamesSplitsDropsAndRemovesDuplicates()
    {
        var result = Mapping.Map(["British Superbikes", "2011", "MCE British Superbikes", "brands hatch", "bsb"]);
        Assert.Equal(["bsb", "mce insurance", "brands hatch"], result);
    }

    [Fact]
    public void Map_KeepsTeamAndAddsMake()
    {
        Assert.Equal(["rapid solicitors kawasaki", "kawasaki"], Mapping.Map(["rapid solicitors kawasaki"]));
    }

    [Fact]
    public void Plan_NotYetMigrated_WritesListAndRemovesOldString()
    {
        var row = PhotoRow.From(JObject.Parse("""{ "id": "1", "GalleryId": "g", "TagsCsv": "british superbikes,2011,brands hatch", "_etag": "e" }"""));
        var (after, needsWrite) = row.Plan(Mapping);

        Assert.Equal(["bsb", "brands hatch"], after);
        Assert.True(needsWrite);
        Assert.True(row.HasTagsCsv);
        Assert.Null(row.Tags);
    }

    [Fact]
    public void Plan_AlreadyMigrated_NeedsNothing()
    {
        var row = PhotoRow.From(JObject.Parse("""{ "id": "1", "GalleryId": "g", "Tags": ["bsb", "brands hatch"] }"""));
        Assert.False(row.Plan(Mapping).NeedsWrite);
    }

    [Fact]
    public void Plan_SavedBySiteSinceDeploy_CleansListUp()
    {
        // a photo the site has saved since the deploy has a raw Tags list and no TagsCsv
        var row = PhotoRow.From(JObject.Parse("""{ "id": "1", "GalleryId": "g", "Tags": ["british superbikes", "brands hatch"] }"""));
        var (after, needsWrite) = row.Plan(Mapping);

        Assert.Equal(["bsb", "brands hatch"], after);
        Assert.True(needsWrite);
        Assert.False(row.HasTagsCsv);
    }

    [Fact]
    public void Plan_EmptyOldStringNextToList_IsRemoved()
    {
        var row = PhotoRow.From(JObject.Parse("""{ "id": "1", "GalleryId": "g", "Tags": ["bsb"], "TagsCsv": "" }"""));
        Assert.True(row.Plan(Mapping).NeedsWrite);
    }

    [Fact]
    public void Load_ReadsTheRealMapping()
    {
        var mapping = TagMapping.Load(MappingCsvPath);

        Assert.True(mapping.Count > 1000);
        Assert.Equal(["bsb"], mapping.Map(["british superbikes"]));
        Assert.Equal(["tommy hill"], mapping.Map(["33 tommy hill"]));
        Assert.Empty(mapping.Map(["2011"]));
        Assert.Equal(["london"], mapping.Map(["london"]));
    }

    [Fact]
    public void RealMapping_SecondRunChangesNothing()
    {
        // so a rerun of the job, e.g. after stopping it, only writes the photos it hadn't reached
        var mapping = TagMapping.Load(MappingCsvPath);
        var tags = TagMapping.ParseCsv(File.ReadAllText(MappingCsvPath)).Skip(1).Select(r => r[0]).ToList();

        foreach (var tag in tags)
        {
            var once = mapping.Map([tag]);
            Assert.Equal(once, mapping.Map(once));
        }
    }

    [Theory]
    [InlineData("""{ "id": "1", "GalleryId": "g" }""", "marc marquez|honda", true)]                          // no Tags at all
    [InlineData("""{ "id": "1", "GalleryId": "g", "Tags": [] }""", "marc marquez|honda", true)]
    [InlineData("""{ "id": "1", "GalleryId": "g", "Tags": ["2011", "honda"] }""", "2011|honda|marc marquez", true)] // drops nothing
    [InlineData("""{ "id": "1", "GalleryId": "g", "Tags": ["marc marquez", "honda"] }""", "marc marquez|honda", false)]
    [InlineData("""{ "id": "2", "GalleryId": "g", "Tags": ["jonny rea"] }""", "jonathan rea", true)]          // no suggestions, old name
    [InlineData("""{ "id": "2", "GalleryId": "g", "Tags": ["honda"] }""", "honda", false)]
    [InlineData("""{ "id": "2", "GalleryId": "g" }""", "", false)]
    [InlineData("""{ "id": "2", "GalleryId": "g", "Tags": [], "TagsCsv": null }""", "", false)]
    [InlineData("""{ "id": "1", "GalleryId": "g", "TagsCsv": "" }""", "marc marquez|honda", true)]
    public void PlanSuggestions_AddsMissingTagsAndReplacesOldNames(string document, string expected, bool needsWrite)
    {
        var suggestions = new TagSuggestions(new Dictionary<string, List<string>> { ["1"] = ["marc marquez", "honda"] });
        var plan = PhotoRow.From(JObject.Parse(document)).Plan(suggestions);

        Assert.Equal(expected, string.Join('|', plan.After));
        Assert.Equal(needsWrite, plan.NeedsWrite);
    }

    [Fact]
    public void LoadSuggestions_ReadsPhotosFileAndRejectsOthers()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "id,gallery id,title,tags now,suggested\n1,g,\"Honda, \"\"fast\"\"\",,honda|bsb\n");
            Assert.Equal(["honda", "bsb"], TagSuggestions.Load(path).AddTo("1", []));
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Throws<InvalidDataException>(() => TagSuggestions.Load(MappingCsvPath));
    }

    [Fact]
    public void ParseCsv_HandlesQuotedFields()
    {
        var rows = TagMapping.ParseCsv("tag,becomes\r\n\"a, b\",\"say \"\"hi\"\"\"\nlast,row").ToList();
        Assert.Equal([["tag", "becomes"], ["a, b", "say \"hi\""], ["last", "row"]], rows);
    }

    [Theory]
    [InlineData("prod apply")]
    [InlineData("prod undo --log x")]
    [InlineData("test undo")]
    [InlineData("live dry-run")]
    [InlineData("test dry-run --limt 5")]
    [InlineData("prod apply --suggestions x")]
    [InlineData("test apply --suggestions x --mapping y")]
    public void Options_RejectsUnsafeOrInvalidArguments(string args)
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(args.Split(' ')));
    }

    [Fact]
    public void Options_ProdApplyWithConfirmation()
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        var options = Options.Parse(["prod", "apply", "--confirm", "prod", "--max-ru", "80"]);

        Assert.Equal("PhotoGalleriesProd", options.DatabaseName);
        Assert.Equal(Mode.Apply, options.Mode);
        Assert.Equal(80, options.MaxRequestUnitsPerSecond);
    }
}
