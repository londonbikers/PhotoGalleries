using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;

namespace LB.PhotoGalleries.Tests;

public class HelpersTests
{
    [Theory]
    [InlineData("alan duffus m%2Fcs", "alan duffus m/cs")]
    [InlineData("alan duffus m%2fcs", "alan duffus m/cs")]
    [InlineData("bsb", "bsb")]
    [InlineData(null, null)]
    public void DecodeSlashes_OnlyChangesSlashes(string? value, string? expected)
    {
        Assert.Equal(expected, Helpers.DecodeSlashes(value));
    }

    [Fact]
    public void ToScriptJson_EscapesCharactersThatCouldEndTheScriptBlock()
    {
        const string name = "</script><div data-bind=\"text: 1\">'&";

        var json = Helpers.ToScriptJson(new { Name = name }).ToString()!;

        Assert.DoesNotContain("<", json);
        Assert.DoesNotContain(">", json);
        Assert.DoesNotContain("&", json);
        Assert.DoesNotContain("'", json);
        Assert.Equal(name, JsonConvert.DeserializeAnonymousType(json, new { Name = "" })!.Name);
    }

    [Theory]
    [InlineData(25, 25)]
    [InlineData(100, 100)]
    [InlineData(null, Helpers.DefaultAdminPageSize)]
    [InlineData(0, Helpers.DefaultAdminPageSize)]
    [InlineData(-5, Helpers.DefaultAdminPageSize)]
    [InlineData(1000, Helpers.DefaultAdminPageSize)]
    [InlineData(30, Helpers.DefaultAdminPageSize)]
    public void GetAdminPageSize_OnlyAllowsTheOfferedPageSizes(int? requested, int expected)
    {
        Assert.Equal(expected, Helpers.GetAdminPageSize(requested));
    }

    [Theory]
    [InlineData("brands-hatch-2021", "Brands Hatch 2021", true)]
    [InlineData("q&a?", "Q&A?", true)]
    [InlineData("brands-hatch", "Brands Hatch 2021", false)]
    [InlineData("Brands-Hatch-2021", "Brands Hatch 2021", false)]
    [InlineData("anything", "Brands Hatch 2021", false)]
    [InlineData(null, "Brands Hatch 2021", false)]
    public void IsCanonicalUrlName_OnlyMatchesTheEncodedName(string? urlName, string name, bool expected)
    {
        Assert.Equal(expected, Helpers.IsCanonicalUrlName(urlName, name));
    }

    /// <summary>
    /// site.js has its own EncodeParamForUrl() for links built in the browser. These expected values came from running
    /// it, so if this fails the two have drifted apart and browser-built links will be redirected on every click.
    /// </summary>
    [Theory]
    [InlineData("Rd. 3 - Silverstone", "rd.-3-_-silverstone")]
    [InlineData("A  B", "a--b")]
    [InlineData("-lead/trail-", "_lead-trail_")]
    [InlineData("O'Neil (UK) @ #1", "oneil-uk--1")]
    [InlineData("Q&A?", "q&a?")]
    [InlineData("Ducati MotoGP 2020 - Round 8 Catalunya", "ducati-motogp-2020-_-round-8-catalunya")]
    [InlineData("Moto2 / Moto3", "moto2---moto3")]
    public void EncodeParamForUrl_MatchesTheSiteJsVersion(string name, string expected)
    {
        Assert.Equal(expected, Helpers.EncodeParamForUrl(name));
    }

    [Theory]
    [InlineData("https://photos.example.com", "/i/1/2/name")]
    [InlineData("https://photos.example.com/", "/i/1/2/name")]
    [InlineData("https://photos.example.com/", "i/1/2/name")]
    public void GetAbsoluteUrl_JoinsWithOneSlash(string baseUrl, string path)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["BaseUrl"] = baseUrl }).Build();

        Assert.Equal("https://photos.example.com/i/1/2/name", Helpers.GetAbsoluteUrl(config, path));
    }

    [Theory]
    [InlineData("1.0.0+9E914BC76205DBB8F072BB1B69263FE796F45FDB", "9e914bc76205dbb8f072bb1b69263fe796f45fdb")]
    [InlineData("1.0.0+9e914bc", "9e914bc")]
    [InlineData("1.0.0", null)]
    [InlineData("1.0.0+", null)]
    [InlineData("1.0.0+local-build", null)]
    [InlineData(null, null)]
    public void GetCommitHash_ReadsTheHashAfterThePlus(string? informationalVersion, string? expected)
    {
        Assert.Equal(expected, Helpers.GetCommitHash(informationalVersion));
    }

    [Fact]
    public void GetAvatarTint_IsStableForAKey()
    {
        // fixed values: a hash that changed between runs or releases would give people a different colour each time
        Assert.Equal(5, Helpers.GetAvatarTint("49eb14f1a68044a2ba1c9cee4474331a"));
        Assert.Equal(3, Helpers.GetAvatarTint("c1046fffeede4e9da77a7b3996eaf2de"));
        Assert.Equal(1, Helpers.GetAvatarTint("f2ca62d2e287409f9f6df3207aa98e31"));
        Assert.Equal(1, Helpers.GetAvatarTint(""));
        Assert.Equal(1, Helpers.GetAvatarTint(null));
    }

    [Fact]
    public void GetAvatarTint_SpreadsPeopleAcrossEveryTint()
    {
        var tints = Enumerable.Range(0, 300).Select(_ => Helpers.GetAvatarTint(Guid.NewGuid().ToString("N"))).ToList();

        Assert.All(tints, t => Assert.InRange(t, 0, Helpers.AvatarTintCount - 1));
        Assert.Equal(Helpers.AvatarTintCount, tints.Distinct().Count());
    }

    [Theory]
    [InlineData("andrew&7", "A")]
    [InlineData("Sammo", "S")]
    [InlineData("  mike", "M")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void GetInitial_IsTheFirstLetterInCapitals(string? name, string expected)
    {
        Assert.Equal(expected, Helpers.GetInitial(name));
    }

    [Fact]
    public void DeployedCommit_IsTheCommitTheSiteWasBuiltFrom()
    {
        // test builds come from the same git checkout as the site, so the SDK stamps both with a commit
        Assert.Matches("^[0-9a-f]{40}$", Helpers.DeployedCommit);
    }

    [Fact]
    public void GetUserPictureUrl_ReturnsTheClaim()
    {
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[]
        {
            new System.Security.Claims.Claim(Helpers.PictureClaimType, "https://example.com/u/1.jpg")
        }, "test"));
        Assert.Equal("https://example.com/u/1.jpg", Helpers.GetUserPictureUrl(user));
    }

    [Fact]
    public void GetUserPictureUrl_ReturnsNullWithoutAPicture()
    {
        var noClaim = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
        var blank = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[] { new System.Security.Claims.Claim(Helpers.PictureClaimType, " ") }));
        Assert.Null(Helpers.GetUserPictureUrl(noClaim));
        Assert.Null(Helpers.GetUserPictureUrl(blank));
        Assert.Null(Helpers.GetUserPictureUrl(null));
    }

    [Theory]
    [InlineData("One.\r\n\r\nTwo.", "One.", "Two.")]
    [InlineData("One.\r\n \r\nTwo.\r\n\t\r\nThree.", "One.", "Two.\r\n\r\nThree.")]
    [InlineData("One.\n\nTwo.", "One.", "Two.")]
    [InlineData("One.\n\n\n\nTwo.", "One.", "Two.")]
    [InlineData("One.\r\n\u00a0\r\nTwo.", "One.", "Two.")]
    [InlineData("  One.  \r\n \r\n \r\n  Two.  \r\n\r\n", "One.", "Two.")]
    public void Paragraphs_SplitOnBlankLines(string text, string first, string subsequent)
    {
        Assert.Equal(first, Helpers.GetFirstParagraph(text));
        Assert.Equal(subsequent, Helpers.GetSubsequentParagraphs(text));
    }

    [Theory]
    [InlineData("Just one paragraph.")]
    [InlineData("A line\r\nand the next line, same paragraph.")]
    public void Paragraphs_SingleParagraph(string text)
    {
        Assert.Equal(text, Helpers.GetFirstParagraph(text));
        Assert.Null(Helpers.GetSubsequentParagraphs(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Paragraphs_NoText(string text)
    {
        Assert.Equal(text, Helpers.GetFirstParagraph(text));
        Assert.Null(Helpers.GetSubsequentParagraphs(text));
    }
}
