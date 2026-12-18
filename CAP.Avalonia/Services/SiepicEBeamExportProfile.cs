using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP.Avalonia.Services;

/// <summary>
/// The export profile of a design built entirely from the SiEPIC EBeam PDK (see
/// <see cref="SinglePdkLayoutProfile"/>, which decides it from the components). When the profile
/// resolves, the nazca export routes waveguide interconnect on the PDK's layer/width instead of the
/// legacy global defaults and drops the demofab bb_body frame (1003/0, not in EBeam.lyp) from
/// parametric-straight stubs. Mixed-process, demo, or unstamped designs resolve to null and keep
/// the historical export byte-identically.
/// </summary>
internal sealed class SiepicEBeamExportProfile
{
    private readonly SinglePdkLayoutProfile _profile;

    private SiepicEBeamExportProfile(SinglePdkLayoutProfile profile) => _profile = profile;

    /// <summary>Waveguide width in micrometers of the design's single EBeam cross-section.</summary>
    public double WidthMicrometers => _profile.WidthMicrometers;

    /// <summary>GDS layer of the design's single EBeam cross-section (Si core: 1/0).</summary>
    public int GdsLayer => _profile.GdsLayer;

    /// <summary>Resolves the profile of the canvas, or null (see <see cref="SinglePdkLayoutProfile.Resolve"/>).</summary>
    public static SiepicEBeamExportProfile? Resolve(DesignCanvasViewModel canvas) =>
        SinglePdkLayoutProfile.Resolve(canvas.Components.Select(vm => vm.Component)) is { } profile
            ? new SiepicEBeamExportProfile(profile)
            : null;

    /// <summary>Returns a copy of <paramref name="settings"/> routed on the EBeam cross-section.</summary>
    public InterconnectSettings ApplyTo(InterconnectSettings settings) => _profile.ApplyTo(settings);
}
