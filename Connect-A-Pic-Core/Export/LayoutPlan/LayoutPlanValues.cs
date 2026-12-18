using CAP_Core.Components.Core;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>A GDS (layer, datatype) pair as the layout plan names it.</summary>
/// <param name="Layer">GDS layer number.</param>
/// <param name="DataType">GDS datatype.</param>
public readonly record struct LayoutLayer(int Layer, int DataType);

/// <summary>
/// The waveguide cross-section a route is drawn on. Both members null means "the backend's default
/// cross-section": the Nazca script then writes a bare call (Nazca's default xsection), the native
/// writer draws on <see cref="LayoutExportPlan.DefaultCoreLayer"/> at the interconnect width
/// (<see cref="LayoutExportPlan.DefaultCoreWidthMicrometers"/>).
/// </summary>
/// <param name="WidthMicrometers">Core width stamped by the endpoint pins' process, or null.</param>
/// <param name="GdsLayer">Core GDS layer stamped by the endpoint pins' process, or null.</param>
public readonly record struct LayoutCrossSection(double? WidthMicrometers, int? GdsLayer)
{
    /// <summary>True when neither width nor layer is set: the backend draws its default cross-section.</summary>
    public bool IsBackendDefault => WidthMicrometers is null && GdsLayer is null;
}

/// <summary>
/// One process companion band (cladding / trench / keep-out) drawn along an optical core: it grows
/// <see cref="GrowMicrometers"/> beyond each core edge. The grow is rounded to 0.1 nm, the
/// precision the Nazca xsection definition is written with.
/// </summary>
/// <param name="Layer">Band layer.</param>
/// <param name="GrowMicrometers">Growth beyond each core edge, µm.</param>
public readonly record struct LayoutCompanionBand(LayoutLayer Layer, double GrowMicrometers)
{
    /// <summary>Full band width around a core of <paramref name="coreWidthMicrometers"/>.</summary>
    public double WidthAround(double coreWidthMicrometers) => coreWidthMicrometers + 2 * GrowMicrometers;
}

/// <summary>
/// One end of a planned connection, resolved once from its pin: the app position (µm, Y down),
/// the Nazca position and outward angle. <see cref="Owner"/> is kept only as an identity key for
/// backend-specific lookups (e.g. the Nazca instance names); no geometry is read from it.
/// </summary>
/// <param name="Owner">Component owning the pin (identity only), or null for a detached pin.</param>
/// <param name="PinName">Pin name.</param>
/// <param name="AppX">Absolute app X, µm.</param>
/// <param name="AppY">Absolute app Y (down), µm.</param>
/// <param name="NazcaX">Nazca X, µm.</param>
/// <param name="NazcaY">Nazca Y (up), µm.</param>
/// <param name="NazcaAngleDegrees">Outward pin angle in Nazca space, degrees.</param>
public sealed record LayoutEndpoint(
    Component? Owner, string PinName, double AppX, double AppY,
    double NazcaX, double NazcaY, double NazcaAngleDegrees)
{
    /// <summary>Captures <paramref name="pin"/>, or null.</summary>
    public static LayoutEndpoint? Of(PhysicalPin? pin)
    {
        if (pin == null)
            return null;
        var (appX, appY) = pin.GetAbsolutePosition();
        var (x, y) = NazcaCoordinateMapper.GetPinNazcaPosition(pin);
        return new LayoutEndpoint(pin.ParentComponent, pin.Name, appX, appY, x, y, NazcaCoordinateMapper.GetPinNazcaAngle(pin));
    }
}

/// <summary>A bridge marker where a metal trace crosses an optical waveguide (app coordinates).</summary>
/// <param name="AppX">Crossing X, µm.</param>
/// <param name="AppY">Crossing Y (down), µm.</param>
/// <param name="HalfSizeMicrometers">Half the edge length of the square marker, µm.</param>
public readonly record struct LayoutBridgeMarker(double AppX, double AppY, double HalfSizeMicrometers);

/// <summary>A die outline in app coordinates (top-left corner, µm, Y down).</summary>
/// <param name="X">Left edge, µm.</param>
/// <param name="Y">Top edge, µm.</param>
/// <param name="Width">Width, µm.</param>
/// <param name="Height">Height, µm.</param>
public readonly record struct LayoutRectangle(double X, double Y, double Width, double Height);
