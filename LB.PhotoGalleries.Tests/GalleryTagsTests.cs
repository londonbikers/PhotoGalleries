using LB.PhotoGalleries.Shared;

namespace LB.PhotoGalleries.Tests;

public class GalleryTagsTests
{
    [Theory]
    [InlineData("2024 Bennetts British Superbike Championship Round 6 Brands Hatch", "brands hatch")]
    [InlineData("British Superbikes - R1, Brands Hatch #1", "brands hatch")]
    [InlineData("2023 Bennetts British Superbike Championship Round 9 Oulton Park Park", "oulton park")]
    [InlineData("BSB: Croft", "croft")]
    public void GetMissingCircuit_FindsTheCircuitInTheGalleryName(string galleryName, string circuit)
    {
        Assert.Equal(circuit, GalleryTags.GetMissingCircuit(galleryName, ["bsb", "ryan vickers"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ace Cafe Reunion")]
    [InlineData("Crofton bike night")]                    // not a whole word
    [InlineData("Testing at Silverstone and Snetterton")] // could be either
    public void GetMissingCircuit_IsNullWithoutExactlyOneCircuit(string? galleryName)
    {
        Assert.Null(GalleryTags.GetMissingCircuit(galleryName, []));
    }

    [Theory]
    [InlineData("brands hatch")]
    [InlineData("oulton park")] // the photo's own keywords know better than the gallery name
    public void GetMissingCircuit_IsNullWhenThePhotoHasACircuit(string tag)
    {
        Assert.Null(GalleryTags.GetMissingCircuit("BSB Round 6 Brands Hatch", ["bsb", tag]));
    }
}
