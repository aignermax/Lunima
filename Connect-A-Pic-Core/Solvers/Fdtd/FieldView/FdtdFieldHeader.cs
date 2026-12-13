namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// JSON header of the binary field format: every scalar and list of an
/// <see cref="FdtdFieldData"/> except the pixel maps, which follow as float16.
/// </summary>
internal sealed class FdtdFieldHeader
{
    public Setup.FdtdSetup? Setup { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double MinX { get; set; }
    public double MinY { get; set; }
    public double MaxX { get; set; }
    public double MaxY { get; set; }
    public bool Is3D { get; set; }
    public double? SliceZ { get; set; }
    public string ExcitedPort { get; set; } = string.Empty;
    public string SnapshotComponent { get; set; } = string.Empty;
    public string SourceLabel { get; set; } = string.Empty;
    public double[] Wavelengths { get; set; } = Array.Empty<double>();
    public double[] FrameTimes { get; set; } = Array.Empty<double>();
    public string FrameTimeUnit { get; set; } = "um/c";
    public OutlinePolygon[] Outline { get; set; } = Array.Empty<OutlinePolygon>();
    public FdtdFieldPortPower? PortPower { get; set; }
    public Volume.FdtdFieldVolumeHeader? Volume { get; set; }

    /// <summary>One outline polygon as a flat [x0, y0, x1, y1, …] list.</summary>
    public sealed class OutlinePolygon
    {
        public int Layer { get; set; }
        public double[] Xy { get; set; } = Array.Empty<double>();
    }

    /// <summary>Largest grid a stored field may claim; real fields stay far below.</summary>
    public const int MaxPixels = 4096 * 4096;

    /// <summary>
    /// Rejects headers a damaged or foreign file can produce (JSON nulls, absurd grids)
    /// before any map is allocated, so a bad file reads as invalid data, never as a crash.
    /// </summary>
    public void EnsureComplete()
    {
        if (Wavelengths == null || FrameTimes == null || Outline == null || ExcitedPort == null
            || SnapshotComponent == null || SourceLabel == null || Outline.Any(p => p?.Xy == null))
            throw new InvalidDataException("Field header is incomplete.");
        Setup?.Validate();
        if (Width <= 0 || Height <= 0 || (long)Width * Height > MaxPixels)
            throw new InvalidDataException($"Field grid {Width}x{Height} is out of range.");
    }

    public static FdtdFieldHeader From(FdtdFieldData field) => new()
    {
        Setup = field.Setup,
        Width = field.Width,
        Height = field.Height,
        MinX = field.MinX,
        MinY = field.MinY,
        MaxX = field.MaxX,
        MaxY = field.MaxY,
        Is3D = field.Is3D,
        SliceZ = field.SliceZ,
        ExcitedPort = field.ExcitedPort,
        SnapshotComponent = field.SnapshotComponent,
        SourceLabel = field.SourceLabel,
        Wavelengths = field.Wavelengths.ToArray(),
        FrameTimes = field.FrameTimes.ToArray(),
        FrameTimeUnit = field.FrameTimeUnit,
        Outline = field.Outline.Select(p => new OutlinePolygon
        {
            Layer = p.Layer,
            Xy = p.Points.SelectMany(pt => new[] { pt.X, pt.Y }).ToArray(),
        }).ToArray(),
        PortPower = field.PortPower,
        Volume = field.Volume == null ? null : CAP_Core.Solvers.Fdtd.FieldView.Volume.FdtdFieldVolumeHeader.From(field.Volume),
    };

    public FdtdFieldData ToField(IReadOnlyList<float[]> intensity, IReadOnlyList<float[]> frames) => new()
    {
        Setup = Setup,
        Width = Width,
        Height = Height,
        MinX = MinX,
        MinY = MinY,
        MaxX = MaxX,
        MaxY = MaxY,
        Is3D = Is3D,
        SliceZ = SliceZ,
        ExcitedPort = ExcitedPort,
        SnapshotComponent = SnapshotComponent,
        SourceLabel = SourceLabel,
        Wavelengths = Wavelengths,
        FrameTimes = FrameTimes,
        FrameTimeUnit = FrameTimeUnit,
        Intensity = intensity,
        Frames = frames,
        Outline = Outline.Select(ToPolygon).ToList(),
        PortPower = PortPower,
    };

    private static FdtdPolygon ToPolygon(OutlinePolygon p)
    {
        var points = new List<FdtdPoint>(p.Xy.Length / 2);
        for (int i = 0; i + 1 < p.Xy.Length; i += 2)
            points.Add(new FdtdPoint(p.Xy[i], p.Xy[i + 1]));
        return new FdtdPolygon { Layer = p.Layer, Points = points };
    }
}
