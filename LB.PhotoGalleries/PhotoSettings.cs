using LB.PhotoGalleries.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LB.PhotoGalleries;

/// <summary>
/// Turns a photo's camera metadata, as read from its EXIF data, into tidy values for the photo page,
/// e.g. "0.02 sec" becomes 1/50s and "NIKON CORPORATION" + "NIKON D70" becomes Nikon D70.
/// Anything that's missing, unrecognised or recorded as unknown comes back as null, so it isn't shown.
/// </summary>
public static class PhotoSettings
{
    public record Setting(string Label, string Value);

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>
    /// The shooting settings to show, in the order a photographer reads them. Settings without a value are left out.
    /// </summary>
    public static IReadOnlyList<Setting> GetSettings(Metadata metadata)
    {
        var settings = new List<Setting>();
        if (metadata == null)
            return settings;

        void Add(string label, string value)
        {
            if (value != null)
                settings.Add(new Setting(label, value));
        }

        Add("Shutter speed", FormatShutterSpeed(metadata.ExposureTime));
        Add("Aperture", FormatAperture(metadata.Aperture));
        Add("ISO", metadata.Iso is > 0 ? metadata.Iso.Value.ToString(Invariant) : null);
        Add("Focal length", FormatFocalLength(metadata.FocalLength));
        Add("Exposure comp.", FormatExposureBias(metadata.ExposureBias));
        Add("Metering", FormatMetering(metadata.MeteringMode));
        Add("White balance", FormatWhiteBalance(metadata.WhiteBalance, metadata.WhiteBalanceMode));
        Add("Flash", FormatFlash(metadata.Flash));
        return settings;
    }

    /// <summary>"1/200 sec" -> 1/200s, "0.02 sec" -> 1/50s, "2.5 sec" -> 2.5s.</summary>
    public static string FormatShutterSpeed(string exposureTime)
    {
        var text = StripUnit(exposureTime, "sec", "s");
        if (text == null)
            return null;

        var fraction = Regex.Match(text, @"^1/(\d+)$");
        if (fraction.Success)
            return $"1/{fraction.Groups[1].Value}s";

        if (!TryParseNumber(text, out var seconds) || seconds <= 0)
            return null;

        return seconds >= 1
            ? seconds.ToString("0.#", Invariant) + "s"
            : $"1/{Math.Round(1 / seconds).ToString("0", Invariant)}s";
    }

    /// <summary>"f/4.0" -> f/4, "f/2.8" -> f/2.8.</summary>
    public static string FormatAperture(string aperture)
    {
        if (string.IsNullOrWhiteSpace(aperture))
            return null;

        var text = Regex.Replace(aperture.Trim(), @"^[fƒ]\s*/\s*", "", RegexOptions.IgnoreCase);
        return TryParseNumber(text, out var value) && value > 0 ? "f/" + value.ToString("0.#", Invariant) : null;
    }

    /// <summary>"28 mm" -> 28mm, "5.8 mm" -> 5.8mm.</summary>
    public static string FormatFocalLength(string focalLength)
    {
        var text = StripUnit(focalLength, "mm");
        return text != null && TryParseNumber(text, out var value) && value > 0 ? value.ToString("0.#", Invariant) + "mm" : null;
    }

    /// <summary>
    /// "0 EV" -> ±0 EV, "1/-3 EV" -> −0.3 EV, "2/3 EV" -> +0.7 EV. Some cameras stored negative values as unsigned
    /// numbers, which read as about 4294.97 too high, e.g. "4294633963/1000000 EV" is −0.3 EV.
    /// </summary>
    public static string FormatExposureBias(string exposureBias)
    {
        var text = StripUnit(exposureBias, "EV");
        if (text == null || !TryParseNumber(text, out var value))
            return null;

        const double unsignedWrap = 4294967296d / 1000000d;
        if (value > 1000)
            value -= unsignedWrap;

        if (Math.Abs(value) > 10)
            return null;

        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (rounded == 0)
            return "±0 EV";

        return (rounded > 0 ? "+" : "\u2212") + Math.Abs(rounded).ToString("0.#", Invariant) + " EV";
    }

    public static string FormatMetering(string meteringMode)
    {
        return meteringMode?.Trim() switch
        {
            "Multi-segment" => "Multi-segment",
            "Center weighted average" => "Centre-weighted",
            "Spot" => "Spot",
            "Average" => "Average",
            "Partial" => "Partial",
            _ => null
        };
    }

    /// <summary>The white balance setting if the camera recorded one, otherwise whether it was auto or manual.</summary>
    public static string FormatWhiteBalance(string whiteBalance, string whiteBalanceMode)
    {
        var setting = whiteBalance?.Trim() switch
        {
            "Cloudy" => "Cloudy",
            "Daylight" => "Daylight",
            "Fine Weather" => "Daylight",
            "Shade" => "Shade",
            "Flash" => "Flash",
            "Florescent" => "Fluorescent",
            "Fluorescent" => "Fluorescent",
            "Daylight Fluorescent" => "Daylight fluorescent",
            "Tungsten (Incandescent)" => "Tungsten",
            "D65" => "D65",
            _ => null
        };
        if (setting != null)
            return setting;

        return whiteBalanceMode?.Trim() switch
        {
            "Auto white balance" => "Auto",
            "Manual white balance" => "Manual",
            _ => null
        };
    }

    /// <summary>"Flash fired, return detected, auto" -> Fired, "Flash did not fire, auto" -> Off.</summary>
    public static string FormatFlash(string flash)
    {
        if (string.IsNullOrWhiteSpace(flash))
            return null;
        if (flash.StartsWith("Flash fired", StringComparison.OrdinalIgnoreCase))
            return "Fired";
        if (flash.StartsWith("Flash did not fire", StringComparison.OrdinalIgnoreCase))
            return "Off";
        return null;
    }

    // makers as cameras record them, and how to show them
    private static readonly (Regex Pattern, string Name)[] Makers =
    {
        (new Regex(@"^NIKON\b", RegexOptions.IgnoreCase), "Nikon"),
        (new Regex(@"^CASIO\b", RegexOptions.IgnoreCase), "Casio"),
        (new Regex(@"^(EASTMAN )?KODAK\b", RegexOptions.IgnoreCase), "Kodak"),
        (new Regex(@"^PENTAX\b", RegexOptions.IgnoreCase), "Pentax"),
        (new Regex(@"^OLYMPUS\b", RegexOptions.IgnoreCase), "Olympus"),
        (new Regex(@"^FUJIFILM\b", RegexOptions.IgnoreCase), "Fujifilm"),
        (new Regex(@"^RICOH\b", RegexOptions.IgnoreCase), "Ricoh"),
        (new Regex(@"^SONY$", RegexOptions.IgnoreCase), "Sony"),
        (new Regex(@"^Sony Ericsson\b", RegexOptions.IgnoreCase), "Sony Ericsson"),
        (new Regex(@"^Minolta\b", RegexOptions.IgnoreCase), "Minolta"),
        (new Regex(@"^Mamiya\b", RegexOptions.IgnoreCase), "Mamiya"),
        (new Regex(@"^Samsung\b", RegexOptions.IgnoreCase), "Samsung"),
        (new Regex(@"^Hasselblad\b", RegexOptions.IgnoreCase), "Hasselblad"),
        (new Regex(@"^(Hewlett-Packard|HP)$", RegexOptions.IgnoreCase), "HP"),
        (new Regex(@"^Joint Photographic Experts Group$", RegexOptions.IgnoreCase), null) // not a maker
    };

    /// <summary>
    /// "NIKON CORPORATION" + "NIKON D70" -> Nikon D70, "CASIO COMPUTER CO.,LTD." + "EX-S600" -> Casio EX-S600.
    /// </summary>
    public static string FormatCameraName(string make, string model)
    {
        make = string.IsNullOrWhiteSpace(make) ? null : make.Trim();
        model = string.IsNullOrWhiteSpace(model) ? null : model.Trim();

        if (make != null)
        {
            foreach (var (pattern, name) in Makers)
            {
                if (!pattern.IsMatch(make))
                    continue;
                make = name;
                break;
            }
        }

        if (model == null)
            return make;
        if (make == null)
            return model;

        // the model often repeats the maker, sometimes in capitals: show it once, in the maker's own spelling
        if (model.StartsWith(make, StringComparison.OrdinalIgnoreCase))
            return make + model[make.Length..];
        if (model.Contains(make, StringComparison.OrdinalIgnoreCase))
            return model;

        return make + " " + model;
    }

    /// <summary>"28.0-200.0 mm f/3.5-5.6" -> 28–200mm f/3.5–5.6, "EF70-200mm f/2.8L USM" -> EF70–200mm f/2.8L USM.</summary>
    public static string FormatLens(string lensMake, string lensModel)
    {
        var lens = string.IsNullOrWhiteSpace(lensModel) ? null : lensModel.Trim();
        var make = string.IsNullOrWhiteSpace(lensMake) ? null : lensMake.Trim();
        if (lens == null)
            return make;
        if (make != null && !lens.Contains(make, StringComparison.OrdinalIgnoreCase))
            lens = make + " " + lens;

        lens = Regex.Replace(lens, @"(\d+)\.0(?!\d)", "$1");
        lens = Regex.Replace(lens, @"(\d)\s+mm\b", "$1mm");
        lens = Regex.Replace(lens, @"(?<=\d)-(?=\d)", "\u2013");
        return lens;
    }

    /// <summary>24 Jul 2005, 14:32</summary>
    public static string FormatTakenDate(DateTime? takenDate)
    {
        return takenDate?.ToString("d MMM yyyy, HH:mm", British);
    }

    /// <summary>3008 × 2000</summary>
    public static string FormatDimensions(int? width, int? height)
    {
        return width is > 0 && height is > 0 ? $"{width} \u00d7 {height}" : null;
    }

    private static string StripUnit(string value, params string[] units)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var text = value.Trim();
        foreach (var unit in units)
        {
            if (text.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
            {
                text = text[..^unit.Length].Trim();
                break;
            }
        }
        return text.Length > 0 ? text : null;
    }

    /// <summary>Parses "0.5", "-2/3" or "1/-3".</summary>
    private static bool TryParseNumber(string text, out double value)
    {
        value = 0;
        var parts = text.Split('/');
        if (parts.Length == 1)
            return double.TryParse(parts[0], NumberStyles.Float, Invariant, out value);
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, Invariant, out var numerator)
            || !double.TryParse(parts[1], NumberStyles.Float, Invariant, out var denominator)
            || denominator == 0)
            return false;
        value = numerator / denominator;
        return true;
    }
}
