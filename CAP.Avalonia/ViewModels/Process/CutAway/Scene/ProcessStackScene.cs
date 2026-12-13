using System;
using System.Collections.Generic;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Scene;

/// <summary>What a part of the cut-away is, in the order the drawing stacks it.</summary>
public enum StackPartKind
{
    /// <summary>A metal line of a metal cross-section (heater or routing).</summary>
    Metal,
    /// <summary>The cladding above the waveguide.</summary>
    UpperCladding,
    /// <summary>The light-guiding core of the selected optical cross-section.</summary>
    Waveguide,
    /// <summary>A companion band (trench, cladding window, keep-out) drawn along every waveguide.</summary>
    Band,
    /// <summary>The cladding below the waveguide.</summary>
    LowerCladding,
    /// <summary>The wafer the chip is built on.</summary>
    Substrate,
    /// <summary>Process-wide rules: minimum gap and fabrication tolerances.</summary>
    Rules,
    /// <summary>A GDS layer that is not drawn as material (etch, opening, marker).</summary>
    OtherLayer,
}

/// <summary>What an <see cref="StackPartKind.OtherLayer"/> does, guessed from its name and description.</summary>
public enum OtherLayerCategory
{
    /// <summary>Not an other layer, or no recognisable purpose.</summary>
    Unassigned,
    /// <summary>Marks where material is etched away or thinned (etch, slab, trench).</summary>
    Shaping,
    /// <summary>Opens a window in the cladding (bond pads, cladding opening).</summary>
    Opening,
    /// <summary>A mark for the fab or tools, not a material (device outline, floorplan, label).</summary>
    Marker,
}

/// <summary>The GDS identity of a layer: the numbers the fab reads from the file.</summary>
/// <param name="LayerName">Layer name in the process.</param>
/// <param name="Layer">GDS layer number.</param>
/// <param name="Datatype">GDS datatype.</param>
/// <param name="Field">Mask polarity ("Light" / "Dark"), when declared.</param>
public sealed record GdsRef(string LayerName, int Layer, int Datatype, string? Field);

/// <summary>One selectable part of the cut-away, shared by the drawing and the parts list.</summary>
/// <param name="Id">Stable key, see <see cref="StackPartIds"/>.</param>
/// <param name="Kind">What the part is.</param>
/// <param name="Name">The process's own name for it (layer or cross-section name).</param>
/// <param name="Material">Material name, when the process declares one.</param>
/// <param name="Gds">GDS layer it is drawn on, when known.</param>
/// <param name="IsSchematic">True when no dimension of the part is declared, so the drawing invents its size.</param>
/// <param name="Category">Purpose of an <see cref="StackPartKind.OtherLayer"/>.</param>
public sealed record StackPart(
    string Id, StackPartKind Kind, string Name, string? Material, GdsRef? Gds, bool IsSchematic,
    OtherLayerCategory Category = OtherLayerCategory.Unassigned);

/// <summary>The selected optical cross-section as drawn; null values are not declared.</summary>
/// <param name="XsectionName">Name of the optical cross-section, null when the process has none.</param>
/// <param name="WidthUm">Design width.</param>
/// <param name="MinWidthUm">Fab minimum width.</param>
/// <param name="MinRadiusUm">Tightest allowed bend radius.</param>
/// <param name="RecommendedRadiusUm">Foundry-recommended bend radius.</param>
public sealed record WaveguideSpec(
    string? XsectionName, double? WidthUm, double? MinWidthUm, double? MinRadiusUm, double? RecommendedRadiusUm);

/// <summary>A companion band drawn on both sides of the waveguide.</summary>
/// <param name="Id">Part id.</param>
/// <param name="Name">Band name.</param>
/// <param name="Role">Foundry meaning of the band.</param>
/// <param name="OffsetUm">Growth beyond each core edge, when declared.</param>
/// <param name="WidthUm">Total band width centred on the core, when declared.</param>
public sealed record BandSpec(string Id, string Name, WaveguideCompanionRole Role, double? OffsetUm, double? WidthUm);

/// <summary>A metal line drawn above the cladding.</summary>
/// <param name="Id">Part id.</param>
/// <param name="Name">Metal cross-section name.</param>
/// <param name="WidthUm">Line width.</param>
/// <param name="IsHeater">True for a heater, which sits right above the waveguide.</param>
public sealed record MetalSpec(string Id, string Name, double WidthUm, bool IsHeater);

/// <summary>
/// Everything the process cut-away draws, built from the process data alone: declared values are
/// carried as numbers, undeclared ones as null, so the drawing can mark them as schematic instead
/// of inventing physical values.
/// </summary>
/// <param name="CoreMaterial">Material with the role "core".</param>
/// <param name="CladdingMaterial">Material with the role "cladding".</param>
/// <param name="CoreThicknessNm">Declared core thickness.</param>
/// <param name="Waveguide">The selected optical cross-section.</param>
/// <param name="Bands">Companion bands.</param>
/// <param name="Metals">Metal lines, heaters first.</param>
/// <param name="MinSpacingUm">Declared minimum waveguide gap.</param>
/// <param name="Parts">All selectable parts, top of the stack first, other layers last.</param>
public sealed record ProcessStackScene(
    string? CoreMaterial, string? CladdingMaterial, double? CoreThicknessNm, WaveguideSpec Waveguide,
    IReadOnlyList<BandSpec> Bands, IReadOnlyList<MetalSpec> Metals, double? MinSpacingUm,
    IReadOnlyList<StackPart> Parts)
{
    /// <summary>The scene of an empty editor.</summary>
    public static ProcessStackScene Empty { get; } = new(
        null, null, null, new WaveguideSpec(null, null, null, null, null),
        Array.Empty<BandSpec>(), Array.Empty<MetalSpec>(), null, Array.Empty<StackPart>());
}

/// <summary>Stable part ids, shared by the drawing, the list and the inspector.</summary>
public static class StackPartIds
{
    /// <summary>The waveguide core.</summary>
    public const string Waveguide = "waveguide";
    /// <summary>The cladding above the core.</summary>
    public const string UpperCladding = "clad-upper";
    /// <summary>The cladding below the core.</summary>
    public const string LowerCladding = "clad-lower";
    /// <summary>The wafer.</summary>
    public const string Substrate = "substrate";
    /// <summary>The process-wide rules.</summary>
    public const string Rules = "rules";

    /// <summary>The id of the metal cross-section <paramref name="name"/>.</summary>
    public static string Metal(string name) => "metal:" + name;

    /// <summary>The id of the companion band <paramref name="name"/>.</summary>
    public static string Band(string name) => "band:" + name;

    /// <summary>The id of the other layer <paramref name="name"/>.</summary>
    public static string Layer(string name) => "layer:" + name;
}
