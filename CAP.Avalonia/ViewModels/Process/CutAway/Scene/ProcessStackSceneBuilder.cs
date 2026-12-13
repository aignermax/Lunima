using System;
using System.Collections.Generic;
using System.Linq;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Scene;

/// <summary>
/// Builds the <see cref="ProcessStackScene"/> of a process. Layers referenced by an optical
/// cross-section are the core, layers of a metal cross-section are metal, companion bands keep
/// their declared role, and every remaining GDS layer is listed as an other layer instead of being
/// placed in a physical stack the process does not describe.
/// </summary>
public static class ProcessStackSceneBuilder
{
    private const string CoreRole = "core";
    private const string CladdingRole = "cladding";
    private const string HeaterWord = "heat";
    private static readonly string[] CoreLayerNames = { "wg", "waveguide", "core" };

    /// <summary>
    /// Builds the scene, drawing the optical cross-section named <paramref name="selectedXsection"/>
    /// or, when absent, the first optical one.
    /// </summary>
    public static ProcessStackScene Build(ProcessDefinition process, string? selectedXsection)
    {
        var optical = process.Xsections.Where(x => x.Kind == XsectionKind.Optical).ToList();
        var waveguideXs = optical.FirstOrDefault(x => x.Name == selectedXsection) ?? optical.FirstOrDefault();
        var coreLayer = FindCoreLayer(process, waveguideXs);
        var waveguide = waveguideXs == null
            ? new WaveguideSpec(null, null, null, null, null)
            : new WaveguideSpec(waveguideXs.Name, waveguideXs.WidthUm, waveguideXs.MinWidthUm,
                waveguideXs.MinRadiusUm, waveguideXs.RecommendedRadiusUm);
        var bands = (process.WaveguideCompanionLayers ?? new List<ProcessCompanionLayer>())
            .Select(b => new BandSpec(StackPartIds.Band(b.Name), b.Name, b.Role, b.OffsetUm, b.WidthUm)).ToList();
        var metalXs = process.Xsections.Where(x => x.Kind == XsectionKind.Metal)
            .OrderByDescending(IsHeater).ToList();
        var metals = metalXs.Select(x => new MetalSpec(StackPartIds.Metal(x.Name), x.Name, x.WidthUm, IsHeater(x))).ToList();

        var core = MaterialByRole(process, CoreRole);
        var cladding = MaterialByRole(process, CladdingRole);
        var parts = new List<StackPart>();
        parts.AddRange(metalXs.Select(x => new StackPart(
            StackPartIds.Metal(x.Name), StackPartKind.Metal, x.Name, null, GdsOf(process, x.Layers.FirstOrDefault()), false)));
        parts.Add(new StackPart(StackPartIds.UpperCladding, StackPartKind.UpperCladding, cladding ?? string.Empty, cladding, null, true));
        parts.Add(new StackPart(StackPartIds.Waveguide, StackPartKind.Waveguide, waveguideXs?.Name ?? coreLayer?.Name ?? string.Empty,
            core, coreLayer == null ? null : ToGds(coreLayer), process.CoreThicknessNm == null || waveguideXs == null));
        parts.AddRange((process.WaveguideCompanionLayers ?? new List<ProcessCompanionLayer>()).Select(b => new StackPart(
            StackPartIds.Band(b.Name), StackPartKind.Band, b.Name, null, new GdsRef(b.Name, b.Layer, b.Datatype, null), false)));
        parts.Add(new StackPart(StackPartIds.LowerCladding, StackPartKind.LowerCladding, cladding ?? string.Empty, cladding, null, true));
        parts.Add(new StackPart(StackPartIds.Substrate, StackPartKind.Substrate, string.Empty, null, null, true));
        parts.Add(new StackPart(StackPartIds.Rules, StackPartKind.Rules, process.Name, null, null, process.MinWaveguideSpacingUm == null));
        parts.AddRange(OtherLayers(process, coreLayer));

        return new ProcessStackScene(core, cladding, process.CoreThicknessNm, waveguide, bands, metals,
            process.MinWaveguideSpacingUm, parts);
    }

    private static IEnumerable<StackPart> OtherLayers(ProcessDefinition process, ProcessLayer? coreLayer)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var xs in process.Xsections)
            used.UnionWith(xs.Layers.Where(name => name != null));
        if (coreLayer != null)
            used.Add(coreLayer.Name);
        var bands = process.WaveguideCompanionLayers ?? new List<ProcessCompanionLayer>();
        return process.Layers
            .Where(l => l.Name != null && !used.Contains(l.Name))
            .Where(l => !bands.Any(b => string.Equals(b.Name, l.Name, StringComparison.OrdinalIgnoreCase)
                                        || (b.Layer == l.Layer && b.Datatype == l.Datatype)))
            .Select(l => new StackPart(StackPartIds.Layer(l.Name), StackPartKind.OtherLayer, l.Name, null, ToGds(l), false,
                OtherLayerCategorizer.Categorize(l.Name, l.Description)));
    }

    private static ProcessLayer? FindCoreLayer(ProcessDefinition process, ProcessXsection? waveguideXs)
    {
        var declared = waveguideXs?.Layers.Select(name => FindLayer(process, name)).FirstOrDefault(l => l != null);
        if (declared != null)
            return declared;
        return process.Layers.FirstOrDefault(l => l.Name != null
            && CoreLayerNames.Contains(l.Name.ToLowerInvariant()))
            ?? process.Layers.FirstOrDefault(l => l.Description?.Contains(CoreRole, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static GdsRef? GdsOf(ProcessDefinition process, string? layerName) =>
        FindLayer(process, layerName) is { } layer ? ToGds(layer) : null;

    private static ProcessLayer? FindLayer(ProcessDefinition process, string? name) =>
        name == null ? null : process.Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));

    private static GdsRef ToGds(ProcessLayer layer) => new(layer.Name, layer.Layer, layer.Datatype, layer.Field);

    private static bool IsHeater(ProcessXsection xs) =>
        xs.Name.Contains(HeaterWord, StringComparison.OrdinalIgnoreCase)
        || xs.Layers.Any(l => l != null && l.Contains(HeaterWord, StringComparison.OrdinalIgnoreCase));

    private static string? MaterialByRole(ProcessDefinition process, string role) =>
        process.Materials.FirstOrDefault(m => string.Equals(m.Role, role, StringComparison.OrdinalIgnoreCase))?.Name;
}
