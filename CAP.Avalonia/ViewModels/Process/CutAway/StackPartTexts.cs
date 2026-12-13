using System;
using System.Linq;
using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP.Avalonia.ViewModels.Process.CutAway;

/// <summary>The plain-language texts of a part: what it is called, what it does, its key value.</summary>
/// <param name="Title">Plain name, e.g. "Waveguide core".</param>
/// <param name="What">One sentence on what the part does.</param>
/// <param name="Summary">Key value, e.g. "300 nm thick · 1.2 µm wide".</param>
public sealed record StackPartText(string Title, string What, string Summary);

/// <summary>
/// Writes the plain-language texts of cut-away parts, so the drawing, the parts list, the hover
/// card and the inspector all describe a part the same way. Process jargon (GDS numbers, layer
/// names) only appears as secondary information.
/// </summary>
public static class StackPartTexts
{
    private const string Prefix = "ProcessCutAway.";
    private const string Separator = " · ";

    /// <summary>Returns the texts of <paramref name="part"/> in <paramref name="scene"/>.</summary>
    public static StackPartText For(StackPart part, ProcessStackScene scene) => part.Kind switch
    {
        StackPartKind.Metal => Metal(part, scene),
        StackPartKind.UpperCladding => new(T("Part.UpperCladding"), T("What.UpperCladding"), CladdingSummary(part)),
        StackPartKind.Waveguide => new(T("Part.Waveguide"), T("What.Waveguide"), WaveguideSummary(scene)),
        StackPartKind.Band => Band(part, scene),
        StackPartKind.LowerCladding => new(T("Part.LowerCladding"), T("What.LowerCladding"), CladdingSummary(part)),
        StackPartKind.Substrate => new(T("Part.Substrate"), T("What.Substrate"), T("Value.NotSpecified")),
        StackPartKind.Rules => new(T("Part.Rules"), T("What.Rules"), RulesSummary(scene)),
        _ => Other(part),
    };

    /// <summary>"Silicon nitride (Si3N4)" for a known material, the bare name otherwise.</summary>
    public static string MaterialDisplay(string? material)
    {
        if (string.IsNullOrWhiteSpace(material))
            return T("Value.MaterialNotSpecified");
        var key = Prefix + "Material." + material.Trim();
        var common = LocalizationService.Instance.Translate(key);
        return common == key || string.Equals(common, material, StringComparison.OrdinalIgnoreCase)
            ? material
            : $"{common} ({material})";
    }

    /// <summary>"GDS 203/0" for a GDS reference.</summary>
    public static string Gds(GdsRef gds) =>
        string.Format(CultureInfo.InvariantCulture, T("Value.Gds"), gds.Layer, gds.Datatype);

    /// <summary>Translates a key below the cut-away prefix.</summary>
    public static string T(string key) => LocalizationService.Instance.Translate(Prefix + key);

    /// <summary>Formats a translated pattern with culture-invariant numbers.</summary>
    public static string F(string key, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(key), args);

    private static StackPartText Metal(StackPart part, ProcessStackScene scene)
    {
        var metal = scene.Metals.FirstOrDefault(m => m.Id == part.Id);
        var heater = metal?.IsHeater == true;
        var summary = metal == null ? string.Empty : F("Value.Width", Num(ProcessValueField.WidthUm, metal.WidthUm));
        return new(T(heater ? "Part.Heater" : "Part.Routing"), T(heater ? "What.Heater" : "What.Routing"),
            Join(summary, T("Value.ThicknessNotSpecified")));
    }

    private static StackPartText Band(StackPart part, ProcessStackScene scene)
    {
        var band = scene.Bands.FirstOrDefault(b => b.Id == part.Id);
        var role = band?.Role ?? WaveguideCompanionRole.Trench;
        var summary = band?.OffsetUm is { } offset ? F("Value.BandOffset", Num(ProcessValueField.BandOffsetUm, offset))
            : band?.WidthUm is { } width ? F("Value.BandWidth", Num(ProcessValueField.BandOffsetUm, width))
            : T("Value.NotSpecified");
        return new(T("Part.Band." + role), T("What.Band." + role), summary);
    }

    // Several layers share a category (a PDK may have two marker layers), so the layer's own name
    // is the title and the category becomes the summary.
    private static StackPartText Other(StackPart part) =>
        new(part.Name, T("What.Other." + part.Category),
            Join(T("Part.Other." + part.Category), part.Gds == null ? string.Empty : Gds(part.Gds)));

    private static string WaveguideSummary(ProcessStackScene scene)
    {
        var thickness = scene.CoreThicknessNm is { } t
            ? F("Value.Thickness", Num(ProcessValueField.CoreThicknessNm, t)) : T("Value.ThicknessNotSpecified");
        var width = scene.Waveguide.WidthUm is { } w
            ? F("Value.Width", Num(ProcessValueField.WidthUm, w)) : T("Value.WidthNotSpecified");
        return Join(thickness, width);
    }

    private static string CladdingSummary(StackPart part) =>
        Join(MaterialDisplay(part.Material), T("Value.ThicknessNotSpecified"));

    private static string RulesSummary(ProcessStackScene scene) =>
        scene.MinSpacingUm is { } gap ? F("Value.Gap", Num(ProcessValueField.MinSpacingUm, gap)) : T("Value.GapNotSpecified");

    private static string Num(ProcessValueField field, double value) => ProcessValueEditor.Format(field, value);

    private static string Join(string first, string second) =>
        string.IsNullOrEmpty(first) ? second : string.IsNullOrEmpty(second) ? first : first + Separator + second;
}
