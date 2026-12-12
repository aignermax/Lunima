namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Orbit camera of the 3D field view: yaw about the chip normal, pitch above the chip plane,
/// zoom and a screen-space pan. Orthographic, so sizes stay comparable while orbiting.
/// </summary>
/// <param name="YawDegrees">Rotation about z.</param>
/// <param name="PitchDegrees">Elevation above the chip plane (−89…89).</param>
/// <param name="Zoom">Magnification; 1 fits the whole volume.</param>
/// <param name="PanX">Horizontal screen offset in pixels.</param>
/// <param name="PanY">Vertical screen offset in pixels.</param>
public sealed record FdtdVolumeCamera(double YawDegrees, double PitchDegrees, double Zoom, double PanX, double PanY)
{
    /// <summary>Oblique view from the front left, the volume filling the view.</summary>
    public static FdtdVolumeCamera Default { get; } = new(-35, 35, 1, 0, 0);

    /// <summary>Smallest and largest zoom.</summary>
    public const double MinZoom = 0.25, MaxZoom = 20;

    private const double MaxPitch = 89;

    /// <summary>Camera rotated by the given angles; pitch stays short of the poles.</summary>
    public FdtdVolumeCamera Orbit(double deltaYawDegrees, double deltaPitchDegrees) => this with
    {
        YawDegrees = (YawDegrees + deltaYawDegrees) % 360,
        PitchDegrees = Math.Clamp(PitchDegrees + deltaPitchDegrees, -MaxPitch, MaxPitch),
    };

    /// <summary>Camera zoomed by <paramref name="factor"/>, within the zoom limits.</summary>
    public FdtdVolumeCamera Zoomed(double factor) => this with { Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom) };

    /// <summary>Camera moved by a screen offset in pixels.</summary>
    public FdtdVolumeCamera Panned(double dx, double dy) => this with { PanX = PanX + dx, PanY = PanY + dy };
}

/// <summary>
/// Projects µm coordinates of a volume onto view pixels for a camera and view size. The
/// renderer and the outline drawing share one projector, so the field and the waveguide line up.
/// </summary>
public sealed class FdtdVolumeProjector
{
    private const double FillFraction = 0.9;
    private readonly double _cx, _cy, _cz, _scale, _originX, _originY;
    private readonly double _cosYaw, _sinYaw, _cosPitch, _sinPitch;

    /// <summary>Projector for <paramref name="volume"/> seen by <paramref name="camera"/> in a view of the given size.</summary>
    public FdtdVolumeProjector(FdtdFieldVolume volume, FdtdVolumeCamera camera, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(camera);
        _cx = (volume.MinX + volume.MaxX) / 2;
        _cy = (volume.MinY + volume.MaxY) / 2;
        _cz = (volume.MinZ + volume.MaxZ) / 2;
        var diagonal = Math.Sqrt(Square(volume.MaxX - volume.MinX) + Square(volume.MaxY - volume.MinY)
                                 + Square(volume.MaxZ - volume.MinZ));
        _scale = FillFraction * Math.Min(width, height) / Math.Max(diagonal, double.Epsilon) * camera.Zoom;
        _originX = width / 2.0 + camera.PanX;
        _originY = height / 2.0 + camera.PanY;
        var yaw = camera.YawDegrees * Math.PI / 180;
        var pitch = camera.PitchDegrees * Math.PI / 180;
        (_sinYaw, _cosYaw) = Math.SinCos(yaw);
        (_sinPitch, _cosPitch) = Math.SinCos(pitch);
    }

    /// <summary>Pixels per µm.</summary>
    public double Scale => _scale;

    /// <summary>View position of a µm point; larger depth is closer to the viewer.</summary>
    public (double X, double Y, double Depth) Project(double x, double y, double z)
    {
        var (rx, ry, rz) = Rotate(x - _cx, y - _cy, z - _cz);
        return (_originX + _scale * rx, _originY - _scale * ry, rz);
    }

    /// <summary>A world direction in view space (x right, y up, z toward the viewer).</summary>
    public (double X, double Y, double Z) Rotate(double x, double y, double z)
    {
        var x1 = _cosYaw * x - _sinYaw * y;
        var y1 = _sinYaw * x + _cosYaw * y;
        // The camera looks along +y1 from the front, raised by the pitch: at pitch 0
        // the chip normal points up the screen, at pitch 90 the view is the top view.
        return (x1, _cosPitch * z + _sinPitch * y1, _sinPitch * z - _cosPitch * y1);
    }

    private static double Square(double v) => v * v;
}
