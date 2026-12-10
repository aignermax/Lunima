namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// What determines the cost of an FDTD run: the geometry's footprint, the port count
/// (one simulation per excited port), the mesh and the dimensionality.
/// </summary>
public sealed record FdtdRunFootprint
{
    /// <summary>Geometry extent along x in µm, margins excluded.</summary>
    public double WidthUm { get; init; }

    /// <summary>Geometry extent along y in µm, margins excluded.</summary>
    public double HeightUm { get; init; }

    /// <summary>Number of ports; the solver excites each one in its own simulation.</summary>
    public int PortCount { get; init; } = 1;

    /// <summary>Mesh resolution in pixels per µm.</summary>
    public int Resolution { get; init; } = 20;

    /// <summary>Lateral padding added on both sides along x in µm.</summary>
    public double XMarginUm { get; init; } = 2.0;

    /// <summary>Lateral padding added on both sides along y in µm.</summary>
    public double YMarginUm { get; init; } = 2.0;

    /// <summary>2D or 3D.</summary>
    public FdtdDimensionality Dimensionality { get; init; }

    /// <summary>
    /// Whether the run also records a 3D field volume: a 3D run that captures its field
    /// records the volume for the 3D field view. The estimate charges a volume only then.
    /// </summary>
    public bool CapturesFieldVolume { get; init; }

    /// <summary>True when the solver simulates only the upper half of a z-symmetric 3D stack.</summary>
    public bool UsesZMirror => Dimensionality == FdtdDimensionality.ThreeD && Stack.IsZSymmetric;

    /// <summary>Vertical stack of a 3D run.</summary>
    public Fdtd3DStack Stack { get; init; } = Fdtd3DStack.Default;

    /// <summary>
    /// Footprint of <paramref name="request"/>: the bounding box of its polygons and ports.
    /// </summary>
    public static FdtdRunFootprint FromRequest(FdtdSMatrixRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var xs = request.Polygons.SelectMany(p => p.Points).Select(p => p.X)
            .Concat(request.Ports.Select(p => p.X)).ToList();
        var ys = request.Polygons.SelectMany(p => p.Points).Select(p => p.Y)
            .Concat(request.Ports.Select(p => p.Y)).ToList();
        return new FdtdRunFootprint
        {
            WidthUm = xs.Count == 0 ? 0 : xs.Max() - xs.Min(),
            HeightUm = ys.Count == 0 ? 0 : ys.Max() - ys.Min(),
            PortCount = Math.Max(1, request.Ports.Count),
            Resolution = request.Resolution,
            XMarginUm = request.XMargin,
            YMarginUm = request.YMargin,
            Dimensionality = request.Is3D ? FdtdDimensionality.ThreeD : FdtdDimensionality.TwoD,
            Stack = request.Stack3D,
            CapturesFieldVolume = request.Is3D && request.CaptureField,
        };
    }
}
