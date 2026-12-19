using CAP_Core.Components;
using CAP_Core.Components.Core;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// The layout profile of a design built entirely from the SiEPIC EBeam PDK: every optical pin
/// carries the same process width and GDS layer (siepic-ebeam-pdk.json: strip, 0.5 µm on WG 1/0).
/// When it resolves, the layout routes on that cross-section instead of the global interconnect
/// defaults (Nazca's default layer 1111/0 does not exist in EBeam.lyp) and every route uses its
/// endpoints' stamps. Mixed, demo or unstamped designs resolve to null and keep the defaults.
/// </summary>
/// <param name="WidthMicrometers">Waveguide width of the design's single EBeam cross-section, µm.</param>
/// <param name="GdsLayer">GDS layer of that cross-section (Si core: 1/0).</param>
public sealed record SinglePdkLayoutProfile(double WidthMicrometers, int GdsLayer)
{
    /// <summary>
    /// Resolves the profile when every non-analysis leaf component (groups flattened) comes from a
    /// SiEPIC module and every optical pin carries the same width and layer stamps; else null.
    /// </summary>
    public static SinglePdkLayoutProfile? Resolve(IEnumerable<Component> topLevelComponents)
    {
        var components = topLevelComponents
            .SelectMany(c => c is ComponentGroup group ? group.GetAllComponentsRecursive() : new List<Component> { c })
            .Where(c => !c.IsAnalysisTool && c is not ComponentGroup)
            .ToList();
        if (components.Count == 0 || components.Any(c => !IsSiepic(c)))
            return null;

        var opticalPins = components.SelectMany(c => c.PhysicalPins).Where(p => p.MatterType == MatterType.Light).ToList();
        if (opticalPins.Count == 0 || opticalPins.Any(p => p.WaveguideWidthMicrometers == null || p.Layer == null))
            return null;

        var width = opticalPins[0].WaveguideWidthMicrometers!.Value;
        var layer = opticalPins[0].Layer!.Value;
        return opticalPins.Any(p => p.WaveguideWidthMicrometers != width || p.Layer != layer)
            ? null
            : new SinglePdkLayoutProfile(width, layer);
    }

    /// <summary>Returns a copy of <paramref name="settings"/> routed on this cross-section.</summary>
    public InterconnectSettings ApplyTo(InterconnectSettings settings)
    {
        var resolved = settings.Clone();
        resolved.WidthMicrometers = WidthMicrometers;
        resolved.GdsLayer = GdsLayer;
        return resolved;
    }

    private static bool IsSiepic(Component component) =>
        component.NazcaModuleName?.StartsWith("siepic", StringComparison.OrdinalIgnoreCase) == true;
}
