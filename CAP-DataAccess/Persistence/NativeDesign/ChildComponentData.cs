using CAP_Core.LightCalculation.Photodetection;
using CAP_DataAccess.Persistence.PIR;

namespace CAP_DataAccess.Persistence.NativeDesign;

/// <summary>
/// DTO for a child component within a group, preserving template name for library lookup.
/// </summary>
public class ChildComponentData
{
    public string Identifier { get; set; } = "";

    /// <summary>
    /// Guid string of the component instance (stable unique ID).
    /// Used as the primary lookup key during load; falls back to Identifier for old files.
    /// </summary>
    public string? ComponentGuid { get; set; }

    public string TemplateName { get; set; } = "";

    /// <summary>Instance-local source retained when the component is grouped.</summary>
    public CAP_Core.Components.Core.ComponentSource? SourceOverride { get; set; }

    /// <summary>
    /// PDK source name used to disambiguate templates with the same name.
    /// Null in old files — falls back to name-only lookup.
    /// </summary>
    public string? PdkSource { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public int Rotation { get; set; }

    /// <summary>
    /// Exact continuous rotation in degrees for non-cardinal placements (GDS
    /// import). Null in old files and for cardinal rotations — <see cref="Rotation"/>
    /// alone restores those.
    /// </summary>
    public double? RotationDegrees { get; set; }

    /// <summary>
    /// True when the pins were mirrored across the local horizontal centerline
    /// (GDS STRANS-reflected instance). Null in old files — no mirror.
    /// </summary>
    public bool? Mirrored { get; set; }

    /// <summary>True for imported background geometry inside a group (see <c>ComponentData.IsBackground</c>).</summary>
    public bool? IsBackground { get; set; }

    public double? SliderValue { get; set; }

    /// <summary>
    /// All slider values keyed by slider number. Supersedes
    /// <see cref="SliderValue"/> for multi-parameter components; null in old files.
    /// </summary>
    public Dictionary<int, double>? SliderValues { get; set; }

    public int? LaserWavelengthNm { get; set; }
    public double? LaserPower { get; set; }

    /// <summary>
    /// Absolute laser output power in mW of a light source inside a group. Null in old files and
    /// for the default — 1 mW (0 dBm).
    /// </summary>
    public double? LaserOutputPowerMw { get; set; }

    /// <summary>
    /// False for a coupler inside a group whose laser is switched off (it only passes light on);
    /// null in old files and for the default (laser on).
    /// </summary>
    public bool? LaserEnabled { get; set; }

    /// <summary>Saved receiver assumptions; absent in legacy files, which use the library template.</summary>
    public PhotodetectorDescription? Photodetector { get; set; }

    /// <summary>Saved amplifier declaration; absent for passive components and in legacy files.</summary>
    public CAP_Core.LightCalculation.Amplification.SoaDescription? Amplifier { get; set; }

    public bool? IsLocked { get; set; }
    public string? HumanReadableName { get; set; }
}
