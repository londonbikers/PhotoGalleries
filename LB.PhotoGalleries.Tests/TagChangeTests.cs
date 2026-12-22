using LB.PhotoGalleries.Application.Servers;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Shared;

namespace LB.PhotoGalleries.Tests;

/// <summary>
/// Renaming, merging and deleting tags. These don't call PhotoTags.SetRenames(), which would affect other tests.
/// </summary>
public class TagChangeTests
{
    private static TagChange Rename(string from, params string[] to) => new() { Action = TagChangeAction.Rename, From = from, To = [..to] };

    private static Dictionary<string, List<string>> Aliases() => new()
    {
        ["british superbikes"] = ["bsb"],
        ["rapid solicitors kawasaki"] = ["rapid solicitors kawasaki", "kawasaki"]
    };

    [Fact]
    public void ApplyRenames_OldNamesLeadToTheLatestName()
    {
        var aliases = PhotoTags.ApplyRenames(Aliases(), [Rename("bsb", "superbikes uk"), Rename("superbikes uk", "bennetts bsb")]);

        Assert.Equal(["bennetts bsb"], aliases["british superbikes"]);
        Assert.Equal(["bennetts bsb"], aliases["bsb"]);
        Assert.Equal(["bennetts bsb"], aliases["superbikes uk"]);
    }

    [Fact]
    public void ApplyRenames_CanBeChangedBack()
    {
        var aliases = PhotoTags.ApplyRenames(Aliases(), [Rename("honda", "hrc"), Rename("hrc", "honda")]);

        Assert.False(aliases.ContainsKey("honda"));
        Assert.Equal(["honda"], aliases["hrc"]);
    }

    [Fact]
    public void ApplyRenames_KeepsATeamsMake()
    {
        var aliases = PhotoTags.ApplyRenames(Aliases(), [Rename("rs kawasaki", "rapid solicitors kawasaki", "kawasaki"), Rename("kawasaki", "kawasaki uk")]);

        Assert.Equal(["rapid solicitors kawasaki", "kawasaki uk"], aliases["rapid solicitors kawasaki"]);
        Assert.Equal(["rapid solicitors kawasaki", "kawasaki uk"], aliases["rs kawasaki"]);
    }

    [Fact]
    public void ApplyRenames_DoesNotChangeTheOriginal()
    {
        var aliases = Aliases();
        PhotoTags.ApplyRenames(aliases, [Rename("bsb", "x"), Rename("kawasaki", "y")]);

        Assert.Equal(["bsb"], aliases["british superbikes"]);
        Assert.Equal(["rapid solicitors kawasaki", "kawasaki"], aliases["rapid solicitors kawasaki"]);
    }

    [Theory]
    [InlineData("hond", " HONDA ", "honda")]
    [InlineData("superbike racing", "british superbikes", "bsb")] // an old name for another tag gives the current one
    [InlineData("bsb", "british superbikes", "british superbikes")] // changing it back
    public void GetNewTags_GivesTheCurrentTag(string from, string newName, string expected)
    {
        Assert.Equal([expected], TagChangeServer.GetNewTags(from, newName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("Honda")]
    [InlineData("honda,suzuki")]
    public void GetNewTags_IsNullWhenTheNameCannotBeUsed(string? newName)
    {
        Assert.Null(TagChangeServer.GetNewTags("honda", newName));
    }

    [Fact]
    public void GetChangedTags_RenamesMergesAndDeletes()
    {
        Assert.Equal(["bsb", "honda", "assen"], TagChangeServer.GetChangedTags(["bsb", "hond", "assen"], Rename("hond", "honda")));
        Assert.Equal(["honda", "bsb"], TagChangeServer.GetChangedTags(["honda", "bsb", "hond"], Rename("hond", "honda")));
        Assert.Equal(["bsb"], TagChangeServer.GetChangedTags(["hond", "bsb"], new TagChange { Action = TagChangeAction.Delete, From = "hond" }));
    }

    [Fact]
    public void ApplyChange_UpdatesTheCounts()
    {
        var stats = new TagStats { TotalPhotos = 9, Tags = [new() { Tag = "honda", Photos = 5 }, new() { Tag = "hond", Photos = 2 }] };
        List<TagChangePhoto> photos = [new() { Tags = ["hond"] }, new() { Tags = ["hond", "honda"] }];

        var after = TagServer.ApplyChange(stats, Rename("hond", "honda"), photos);

        var tag = Assert.Single(after.Tags);
        Assert.Equal(("honda", 6), (tag.Tag, tag.Photos));
        Assert.Equal(9, after.TotalPhotos);
    }
}
