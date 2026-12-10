namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Maps component µm (y up, the frame of the FDTD geometry and the field grid) to view
/// pixels (y down), fitting the field extent into a viewport with uniform scale and
/// centring. The heat map and the outline go through the same transform, so they line up.
/// </summary>
public sealed class FdtdFieldViewTransform
{
    private readonly double _minX;
    private readonly double _maxY;

    /// <summary>Pixels per µm.</summary>
    public double Scale { get; }

    /// <summary>Horizontal offset of the field's left edge in the viewport.</summary>
    public double OffsetX { get; }

    /// <summary>Vertical offset of the field's top edge in the viewport.</summary>
    public double OffsetY { get; }

    private FdtdFieldViewTransform(double minX, double maxY, double scale, double offsetX, double offsetY)
    {
        _minX = minX;
        _maxY = maxY;
        Scale = scale;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    /// <summary>
    /// Fits the field extent into a <paramref name="viewWidth"/>×<paramref name="viewHeight"/>
    /// viewport, keeping the aspect ratio (µm are square on screen).
    /// </summary>
    public static FdtdFieldViewTransform Fit(FdtdFieldData field, double viewWidth, double viewHeight)
    {
        ArgumentNullException.ThrowIfNull(field);
        var spanX = field.MaxX - field.MinX;
        var spanY = field.MaxY - field.MinY;
        var scale = Math.Max(0, Math.Min(viewWidth / spanX, viewHeight / spanY));
        var offsetX = (viewWidth - spanX * scale) / 2;
        var offsetY = (viewHeight - spanY * scale) / 2;
        return new FdtdFieldViewTransform(field.MinX, field.MaxY, scale, offsetX, offsetY);
    }

    /// <summary>View position of a component point.</summary>
    public (double X, double Y) ToView(double xUm, double yUm) =>
        (OffsetX + (xUm - _minX) * Scale, OffsetY + (_maxY - yUm) * Scale);

    /// <summary>
    /// Pixel index (row-major, row 0 at the field's bottom edge) that covers a component
    /// point, or -1 when the point lies outside the grid.
    /// </summary>
    public static int PixelIndexAt(FdtdFieldData field, double xUm, double yUm)
    {
        ArgumentNullException.ThrowIfNull(field);
        var col = (int)Math.Floor((xUm - field.MinX) / (field.MaxX - field.MinX) * field.Width);
        var row = (int)Math.Floor((yUm - field.MinY) / (field.MaxY - field.MinY) * field.Height);
        if (col < 0 || col >= field.Width || row < 0 || row >= field.Height)
            return -1;
        return row * field.Width + col;
    }
}
