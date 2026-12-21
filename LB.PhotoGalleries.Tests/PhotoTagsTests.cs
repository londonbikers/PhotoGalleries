using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Shared;
using Newtonsoft.Json;

namespace LB.PhotoGalleries.Tests;

public class PhotoTagsTests
{
    [Theory]
    [InlineData("  Brands   Hatch ", "brands hatch")]
    [InlineData("BSB", "bsb")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normalise_LowerCasesTrimsAndCollapsesSpaces(string tag, string expected)
    {
        Assert.Equal(expected, PhotoTags.Normalise(tag));
    }

    [Fact]
    public void Add_AddsTidiedTag()
    {
        var tags = new List<string> { "one" };
        Assert.True(PhotoTags.Add(tags, " Two "));
        Assert.Equal(["one", "two"], tags);
    }

    [Fact]
    public void Add_DoesNotAddDuplicateIgnoringCase()
    {
        var tags = new List<string> { "one", "two" };
        Assert.False(PhotoTags.Add(tags, " TWO "));
        Assert.Equal(["one", "two"], tags);
    }

    [Fact]
    public void Add_ReplacesOldNameWithCurrentTag()
    {
        var tags = new List<string>();
        PhotoTags.Add(tags, "British Superbikes");
        Assert.Equal(["bsb"], tags);
    }

    [Fact]
    public void Add_TeamNameAlsoAddsItsMake()
    {
        var tags = new List<string>();
        PhotoTags.Add(tags, "rapid solicitors kawasaki");
        Assert.Equal(["rapid solicitors kawasaki", "kawasaki"], tags);
    }

    [Fact]
    public void Add_KeepsTagsThatWereDroppedInTheCleanUp()
    {
        // dropped tags aren't blocked: only renames and splits have aliases
        var tags = new List<string>();
        PhotoTags.Add(tags, "2011");
        Assert.Equal(["2011"], tags);
    }

    [Fact]
    public void AddCsv_AddsEachTag()
    {
        var tags = new List<string>();
        Assert.True(PhotoTags.AddCsv(tags, "one, Two ,,one"));
        Assert.Equal(["one", "two"], tags);
        Assert.False(PhotoTags.AddCsv(tags, ""));
    }

    [Fact]
    public void Remove_RemovesTagIgnoringCase()
    {
        var tags = new List<string> { "one", "two", "three" };
        Assert.True(PhotoTags.Remove(tags, " TWO "));
        Assert.Equal(["one", "three"], tags);
        Assert.False(PhotoTags.Remove(tags, "four"));
    }

    [Fact]
    public void Contains_MatchesWholeTagsOnly()
    {
        var tags = new List<string> { "racefit", "brands hatch" };
        Assert.False(PhotoTags.Contains(tags, "race"));
        Assert.True(PhotoTags.Contains(tags, "Brands Hatch"));
        Assert.False(PhotoTags.Contains(null, "race"));
    }

    [Fact]
    public void TryGetAlias_FindsCurrentTagsForOldName()
    {
        Assert.True(PhotoTags.TryGetAlias("Kawaski", out var current));
        Assert.Equal(["kawasaki"], current);
        Assert.False(PhotoTags.TryGetAlias("bsb", out _));
    }

    [Fact]
    public void FromCsv_TidiesWithoutApplyingAliases()
    {
        Assert.Equal(["british superbikes", "brands hatch"], PhotoTags.FromCsv("British Superbikes, brands  hatch,,british superbikes"));
        Assert.Empty(PhotoTags.FromCsv(null));
    }

    [Fact]
    public void Image_NotYetMigrated_TakesTagsFromOldStringAndDropsItWhenSaved()
    {
        var image = JsonConvert.DeserializeObject<Image>("""{ "id": "1", "TagsCsv": "BSB, brands hatch,bsb" }""")!;

        Assert.Equal(["bsb", "brands hatch"], image.Tags);
        Assert.DoesNotContain("TagsCsv", JsonConvert.SerializeObject(image));
    }

    [Fact]
    public void Image_Migrated_KeepsItsTags()
    {
        var image = JsonConvert.DeserializeObject<Image>("""{ "id": "1", "Tags": ["bsb"] }""")!;
        Assert.Equal(["bsb"], image.Tags);
    }

    [Fact]
    public void Image_WithoutTags_HasEmptyList()
    {
        Assert.Empty(JsonConvert.DeserializeObject<Image>("""{ "id": "1" }""")!.Tags);
        Assert.Empty(JsonConvert.DeserializeObject<Image>("""{ "id": "1", "Tags": null }""")!.Tags);
    }
}
