using LB.PhotoGalleries.Models;

namespace LB.PhotoGalleries.Tests;

/// <summary>
/// The inputs are real values from the photos' EXIF data.
/// </summary>
public class PhotoSettingsTests
{
    [Theory]
    [InlineData("1/60 sec", "1/60s")]
    [InlineData("1/2000 sec", "1/2000s")]
    [InlineData("0.02 sec", "1/50s")]
    [InlineData("0.1 sec", "1/10s")]
    [InlineData("0.5 sec", "1/2s")]
    [InlineData("1 sec", "1s")]
    [InlineData("2.5 sec", "2.5s")]
    [InlineData("30 sec", "30s")]
    [InlineData("10/600 sec", "1/60s")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("0 sec", null)]
    [InlineData("rubbish", null)]
    public void FormatShutterSpeed(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatShutterSpeed(input));

    [Theory]
    [InlineData("f/4.0", "f/4")]
    [InlineData("f/2.8", "f/2.8")]
    [InlineData("f/10.0", "f/10")]
    [InlineData("f/4.8", "f/4.8")]
    [InlineData("f/0.0", null)]
    [InlineData(null, null)]
    public void FormatAperture(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatAperture(input));

    [Theory]
    [InlineData("28 mm", "28mm")]
    [InlineData("5.8 mm", "5.8mm")]
    [InlineData("28.8 mm", "28.8mm")]
    [InlineData("0 mm", null)]
    [InlineData(null, null)]
    public void FormatFocalLength(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatFocalLength(input));

    [Theory]
    [InlineData("0 EV", "±0 EV")]
    [InlineData("1/-3 EV", "\u22120.3 EV")]
    [InlineData("-2/3 EV", "\u22120.7 EV")]
    [InlineData("2/3 EV", "+0.7 EV")]
    [InlineData("1/3 EV", "+0.3 EV")]
    [InlineData("4/3 EV", "+1.3 EV")]
    [InlineData("1 EV", "+1 EV")]
    [InlineData("-0.5 EV", "\u22120.5 EV")]
    [InlineData("-33/100 EV", "\u22120.3 EV")]
    [InlineData("0.33 EV", "+0.3 EV")]
    // negative values a camera stored as unsigned numbers
    [InlineData("4294633963/1000000 EV", "\u22120.3 EV")]
    [InlineData("4293967/1000 EV", "\u22121 EV")]
    [InlineData("134202103/31250 EV", "\u22120.5 EV")]
    [InlineData("67093239/15625 EV", "\u22121 EV")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FormatExposureBias(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatExposureBias(input));

    [Theory]
    [InlineData("Multi-segment", "Multi-segment")]
    [InlineData("Center weighted average", "Centre-weighted")]
    [InlineData("Spot", "Spot")]
    [InlineData("Unknown", null)]
    [InlineData("(Other)", null)]
    [InlineData(null, null)]
    public void FormatMetering(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatMetering(input));

    [Theory]
    [InlineData("Cloudy", "Manual white balance", "Cloudy")]
    [InlineData("Florescent", null, "Fluorescent")]
    [InlineData("Tungsten (Incandescent)", null, "Tungsten")]
    [InlineData("Fine Weather", null, "Daylight")]
    [InlineData("Unknown", "Auto white balance", "Auto")]
    [InlineData("Other", "Manual white balance", "Manual")]
    [InlineData(null, "Auto white balance", "Auto")]
    [InlineData("Unknown", "Unknown (4)", null)]
    [InlineData(null, null, null)]
    public void FormatWhiteBalance(string whiteBalance, string mode, string expected) =>
        Assert.Equal(expected, PhotoSettings.FormatWhiteBalance(whiteBalance, mode));

    [Theory]
    [InlineData("Flash fired, return detected, auto", "Fired")]
    [InlineData("Flash fired", "Fired")]
    [InlineData("Flash did not fire, auto", "Off")]
    [InlineData("Flash did not fire", "Off")]
    [InlineData("Something else", null)]
    [InlineData(null, null)]
    public void FormatFlash(string input, string expected) => Assert.Equal(expected, PhotoSettings.FormatFlash(input));

    [Theory]
    [InlineData("NIKON CORPORATION", "NIKON D70", "Nikon D70")]
    [InlineData("NIKON", "NIKON D2H", "Nikon D2H")]
    [InlineData("Canon", "Canon EOS 10D", "Canon EOS 10D")]
    [InlineData("Canon", "Canon DIGITAL IXUS 400", "Canon DIGITAL IXUS 400")]
    [InlineData("CASIO COMPUTER CO.,LTD.", "EX-S600", "Casio EX-S600")]
    [InlineData("EASTMAN KODAK COMPANY", "KODAK EASYSHARE C330 ZOOM DIGITAL CAMERA", "Kodak EASYSHARE C330 ZOOM DIGITAL CAMERA")]
    [InlineData("OLYMPUS IMAGING CORP.", "E-500", "Olympus E-500")]
    [InlineData("Panasonic", "DMC-FZ30", "Panasonic DMC-FZ30")]
    [InlineData("Joint Photographic Experts Group", "E775", "E775")]
    [InlineData(null, "NIKON D70", "NIKON D70")]
    [InlineData("Canon", null, "Canon")]
    [InlineData(null, null, null)]
    public void FormatCameraName(string make, string model, string expected) =>
        Assert.Equal(expected, PhotoSettings.FormatCameraName(make, model));

    [Theory]
    [InlineData(null, "28.0-200.0 mm f/3.5-5.6", "28\u2013200mm f/3.5\u20135.6")]
    [InlineData(null, "5.8-17.4 mm", "5.8\u201317.4mm")]
    [InlineData(null, "EF70-200mm f/2.8L USM", "EF70\u2013200mm f/2.8L USM")]
    [InlineData(null, "EF-S18-55mm f/3.5-5.6 IS II", "EF-S18\u201355mm f/3.5\u20135.6 IS II")]
    [InlineData("Canon", "EF85mm f/1.8 USM", "Canon EF85mm f/1.8 USM")]
    [InlineData(null, "300mm", "300mm")]
    [InlineData(null, null, null)]
    public void FormatLens(string make, string model, string expected) =>
        Assert.Equal(expected, PhotoSettings.FormatLens(make, model));

    [Fact]
    public void FormatTakenDate() =>
        Assert.Equal("24 Jul 2005, 14:32", PhotoSettings.FormatTakenDate(new DateTime(2005, 7, 24, 14, 32, 10)));

    [Fact]
    public void FormatDimensions()
    {
        Assert.Equal("3008 \u00d7 2000", PhotoSettings.FormatDimensions(3008, 2000));
        Assert.Null(PhotoSettings.FormatDimensions(null, 2000));
    }

    [Fact]
    public void GetSettings_InOrder_AndLeavesOutMissingValues()
    {
        var metadata = new Metadata
        {
            ExposureTime = "0.005 sec", Aperture = "f/5.6", Iso = 200, FocalLength = "105 mm", ExposureBias = "0 EV",
            MeteringMode = "Unknown", WhiteBalance = "Unknown", WhiteBalanceMode = "Auto white balance", Flash = "Flash did not fire"
        };

        var settings = PhotoSettings.GetSettings(metadata);

        Assert.Equal(new[] { "Shutter speed", "Aperture", "ISO", "Focal length", "Exposure comp.", "White balance", "Flash" },
            settings.Select(s => s.Label));
        Assert.Equal(new[] { "1/200s", "f/5.6", "200", "105mm", "±0 EV", "Auto", "Off" }, settings.Select(s => s.Value));
    }

    [Fact]
    public void GetSettings_NothingRecorded()
    {
        Assert.Empty(PhotoSettings.GetSettings(new Metadata()));
        Assert.Empty(PhotoSettings.GetSettings(null));
    }
}
