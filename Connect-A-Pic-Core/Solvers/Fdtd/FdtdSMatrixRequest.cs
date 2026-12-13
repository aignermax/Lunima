using CAP_Core.Solvers.Fdtd.RunPlanning;

namespace CAP_Core.Solvers.Fdtd;

/// <summary>
/// Request for an FDTD S-matrix computation: an exported component GDS plus the
/// ports and simulation settings. Consumed by <see cref="IFdtdSMatrixService"/>
/// and serialised to the JSON contract of <c>scripts/fdtd_sparams.py</c>.
/// </summary>
public record FdtdSMatrixRequest
{
    /// <summary>
    /// Absolute host path to the component's exported GDS file. Optional when
    /// <see cref="Polygons"/> are supplied instead.
    /// </summary>
    public string GdsPath { get; init; } = string.Empty;

    /// <summary>
    /// Geometry polygons to build the component from, as an alternative to
    /// <see cref="GdsPath"/> (e.g. straight from the Nazca preview render).
    /// When non-empty, the solver builds from these and ignores the GDS path.
    /// </summary>
    public IReadOnlyList<FdtdPolygon> Polygons { get; init; } = Array.Empty<FdtdPolygon>();

    /// <summary>Ports to attach to the geometry before solving.</summary>
    public IReadOnlyList<FdtdPort> Ports { get; init; } = Array.Empty<FdtdPort>();

    /// <summary>Non-fatal geometry assumptions to display throughout the run.</summary>
    public IReadOnlyList<FdtdPortWidthWarning> GeometryWarnings { get; init; } = Array.Empty<FdtdPortWidthWarning>();

    /// <summary>Pin diagnostics retained throughout run preparation and progress.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<PinGeometry.PinGeometryDiagnostic> PinDiagnostics { get; init; } = [];

    /// <summary>Silicon layer/datatype the waveguide geometry sits on (default 1/0).</summary>
    public int LayerNumber { get; init; } = 1;

    /// <summary>Silicon datatype (default 0).</summary>
    public int LayerDatatype { get; init; }

    /// <summary>Sweep start wavelength in µm.</summary>
    public double WavelengthStart { get; init; } = 1.5;

    /// <summary>Sweep stop wavelength in µm.</summary>
    public double WavelengthStop { get; init; } = 1.6;

    /// <summary>Number of wavelength points in the sweep.</summary>
    public int WavelengthPoints { get; init; } = 11;

    /// <summary>Mesh resolution in pixels per µm. Higher = more accurate, slower.</summary>
    public int Resolution { get; init; } = 20;

    /// <summary>
    /// When true, runs a full 3D simulation (accurate, expensive). When false,
    /// a 2D approximation (fast, for quick checks). Default false.
    /// </summary>
    public bool Is3D { get; init; }

    /// <summary>Simulation padding in y in µm (must exceed the port mode width).</summary>
    public double YMargin { get; init; } = 2.0;

    /// <summary>Simulation padding in x in µm.</summary>
    public double XMargin { get; init; } = 2.0;

    /// <summary>
    /// Number of MPI ranks (CPU cores) to use. 0 lets the service choose a
    /// memory-safe value. Meep is CPU-only; there is no GPU acceleration.
    /// </summary>
    public int Cores { get; init; }

    /// <summary>
    /// When true, the solver also records the light field of the first port's excitation
    /// (heat map, time snapshots, port flux) for the field view. Costs a little run time
    /// and memory; the S-matrix is unaffected.
    /// </summary>
    public bool CaptureField { get; init; }

    /// <summary>Vertical layer stack of a 3D run; ignored in 2D.</summary>
    public Fdtd3DStack Stack3D { get; init; } = Fdtd3DStack.Default;

    /// <summary>
    /// Wall time after which the run is stopped, or null for the service default. Set from
    /// the run estimate so a long 3D run is not cut off by a timeout sized for 2D.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Copy of this request with the given dimensionality and that mode's default mesh
    /// resolution (<see cref="FdtdResolutionPolicy"/>).
    /// </summary>
    public FdtdSMatrixRequest WithDimensionality(FdtdDimensionality dimensionality)
        => this with
        {
            Is3D = dimensionality == FdtdDimensionality.ThreeD,
            Resolution = FdtdResolutionPolicy.For(dimensionality),
        };

    /// <summary>Copy of this request with a run timeout.</summary>
    public FdtdSMatrixRequest WithTimeout(TimeSpan timeout)
        => this with { Timeout = timeout };
}
