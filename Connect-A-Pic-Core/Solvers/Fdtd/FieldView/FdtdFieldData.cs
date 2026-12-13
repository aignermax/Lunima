using System.Text.Json.Serialization;

namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// The light field an FDTD run computed for one component, reduced to a 2D slice:
/// the simulation plane for a 2D run, the core mid-plane for a 3D run. Holds the
/// steady-state |E|² per swept wavelength plus a short series of time snapshots of
/// one field component, so the dialog can show both a heat map and an animation.
/// All maps share one pixel grid: row-major, row 0 at <see cref="MinY"/>.
/// </summary>
public sealed record FdtdFieldData
{
    /// <summary>Setup of this exact field run, in the same micrometre coordinates.</summary>
    public Setup.FdtdSetup? Setup { get; init; }

    /// <summary>Pixel columns of every map.</summary>
    public int Width { get; init; }

    /// <summary>Pixel rows of every map.</summary>
    public int Height { get; init; }

    /// <summary>Left edge of the field plane in component µm (same frame as the outline).</summary>
    public double MinX { get; init; }

    /// <summary>Bottom edge of the field plane in component µm.</summary>
    public double MinY { get; init; }

    /// <summary>Right edge of the field plane in component µm.</summary>
    public double MaxX { get; init; }

    /// <summary>Top edge of the field plane in component µm.</summary>
    public double MaxY { get; init; }

    /// <summary>Whether the run that produced the field was 3D (the slice is then the core plane).</summary>
    public bool Is3D { get; init; }

    /// <summary>Recorded core-plane z coordinate in µm; null for legacy fields.</summary>
    public double? SliceZ { get; init; }

    /// <summary>Port the source excited, e.g. "o1".</summary>
    public string ExcitedPort { get; init; } = string.Empty;

    /// <summary>Field component of the time snapshots, e.g. "Ez" or "Hz".</summary>
    public string SnapshotComponent { get; init; } = string.Empty;

    /// <summary>Swept wavelengths in µm, aligned with <see cref="Intensity"/>.</summary>
    public IReadOnlyList<double> Wavelengths { get; init; } = Array.Empty<double>();

    /// <summary>Steady-state |E|² per wavelength, each normalised to its own maximum (0…1).</summary>
    public IReadOnlyList<float[]> Intensity { get; init; } = Array.Empty<float[]>();

    /// <summary>Time snapshots of <see cref="SnapshotComponent"/>, normalised to the global peak (−1…1).</summary>
    public IReadOnlyList<float[]> Frames { get; init; } = Array.Empty<float[]>();

    /// <summary>Unit of recorded times: seconds (s) or legacy Meep micrometres/c (um/c).</summary>
    public string FrameTimeUnit { get; init; } = "um/c";

    /// <summary>Simulation time of each snapshot in FrameTimeUnit, aligned with <see cref="Frames"/>.</summary>
    public IReadOnlyList<double> FrameTimes { get; init; } = Array.Empty<double>();

    /// <summary>Waveguide outline the field was computed for, in the same µm frame.</summary>
    public IReadOnlyList<FdtdPolygon> Outline { get; init; } = Array.Empty<FdtdPolygon>();

    /// <summary>Port power measured from the field in the same run, when the solver reported it.</summary>
    public FdtdFieldPortPower? PortPower { get; init; }

    /// <summary>
    /// The 3D field around the whole structure at the centre wavelength, for the slice and 3D
    /// views; null for 2D runs and for 3D runs that did not record a volume.
    /// </summary>
    public Volume.FdtdFieldVolume? Volume { get; init; }

    /// <summary>Human-readable origin, e.g. "Meep 2D" or "Precomputed demo (Meep 2D)".</summary>
    public string SourceLabel { get; init; } = string.Empty;

    /// <summary>Number of pixels per map.</summary>
    public int PixelCount => Width * Height;

    /// <summary>
    /// Throws when the maps do not match the declared grid — a malformed field must
    /// never be drawn misaligned over the component.
    /// </summary>
    public void Validate()
    {
        if (Width <= 0 || Height <= 0 || (long)Width * Height > int.MaxValue)
            throw new InvalidDataException($"Field grid must be positive, got {Width}×{Height}.");
        if (!new[] { MinX, MinY, MaxX, MaxY }.All(double.IsFinite)
            || (SliceZ is { } z && !double.IsFinite(z))
            || Wavelengths.Any(w => !double.IsFinite(w) || w <= 0)
            || FrameTimes.Any(t => !double.IsFinite(t))
            || Intensity.Concat(Frames).Any(m => m.Any(v => !float.IsFinite(v))))
            throw new InvalidDataException("Field contains nonfinite or invalid values.");
        if (PortPower is { } power && (!double.IsFinite(power.InputModePower)
            || !double.IsFinite(power.OutputModePower) || power.InputModePower <= 0
            || power.OutputModePower < 0 || !double.IsFinite(power.WavelengthUm)))
            throw new InvalidDataException("Invalid field mode power.");
        if (!(MaxX > MinX) || !(MaxY > MinY))
            throw new InvalidDataException("Field extent is empty.");
        if (Intensity.Count != Wavelengths.Count)
            throw new InvalidDataException(
                $"{Intensity.Count} intensity maps for {Wavelengths.Count} wavelengths.");
        if (Frames.Count != FrameTimes.Count)
            throw new InvalidDataException($"{Frames.Count} frames for {FrameTimes.Count} frame times.");
        foreach (var map in Intensity.Concat(Frames))
            if (map.Length != PixelCount)
                throw new InvalidDataException($"Map has {map.Length} pixels, grid needs {PixelCount}.");
        Volume?.Validate();
    }
}

/// <summary>
/// Power through the input and output port planes at one wavelength of the same run
/// that produced the S-matrix, taken from the recorded field: the Poynting flux (all
/// light crossing the plane) and the part carried by the fundamental guided mode.
/// The planes are the S-parameter reference planes of the run.
/// </summary>
/// <param name="InputPort">Excited port.</param>
/// <param name="OutputPort">Port whose transmitted power was measured.</param>
/// <param name="WavelengthUm">Wavelength of the measurement in µm.</param>
/// <param name="InputFlux">Net flux through the input port plane (into the device), or NaN when unmeasured.</param>
/// <param name="OutputFlux">Net flux through the output port plane (out of the device), or NaN when unmeasured.</param>
/// <param name="InputModePower">Norm of the field recorded across the input plane; that field is the
/// launched fundamental mode, or Tidy3D's incident power-normalized mode amplitude squared.</param>
/// <param name="OutputModePower">Power of the output field in that same mode, from the overlap of the
/// recorded output field with the input profile (same units), or the outgoing Tidy3D mode amplitude squared.</param>
public sealed record FdtdFieldPortPower(
    string InputPort, string OutputPort, double WavelengthUm,
    [property: JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)] double InputFlux,
    [property: JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)] double OutputFlux,
    double InputModePower, double OutputModePower)
{
    /// <summary>
    /// |S_out,in|² of the same run at <see cref="WavelengthUm"/>, stamped when the field is
    /// stored so the physics check can be repeated when the field is shown again later.
    /// </summary>
    public double? SMatrixTransmission { get; init; }

    /// <summary>
    /// Fundamental-mode transmission from the field — the quantity |S21|² describes —
    /// or NaN when the incoming mode power is not positive.
    /// </summary>
    [JsonIgnore]
    public double Transmission => InputModePower > 0 ? OutputModePower / InputModePower : double.NaN;

    /// <summary>
    /// All light through the output plane relative to the input (higher-order modes and
    /// radiation crossing the plane included), or NaN when the input flux is not positive.
    /// </summary>
    [JsonIgnore]
    public double TotalTransmission => InputFlux > 0 ? OutputFlux / InputFlux : double.NaN;
}
