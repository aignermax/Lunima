namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

/// <summary>
/// Zoom and pan of the light-field view on top of its fitted drawing: a point of the fitted
/// view is drawn at <c>point × Scale + Offset</c>. Immutable; every operation returns a clamped
/// viewport, so the scale stays within [<see cref="MinScale"/>, <see cref="MaxScale"/>] and the
/// zoomed drawing always covers the whole view (no panning into empty space).
/// </summary>
public readonly record struct FieldViewport(double Scale, double OffsetX, double OffsetY)
{
    /// <summary>Smallest scale: the fitted view, where the whole field is visible.</summary>
    public const double MinScale = 1;

    /// <summary>Largest scale; beyond it a field pixel only gets blurrier.</summary>
    public const double MaxScale = 32;

    /// <summary>The fitted view: no zoom, no pan.</summary>
    public static FieldViewport Fit => new(MinScale, 0, 0);

    /// <summary>True when the view shows the fitted drawing.</summary>
    public bool IsFit => Scale <= MinScale && OffsetX == 0 && OffsetY == 0;

    /// <summary>
    /// Zooms by <paramref name="factor"/> around the view point (<paramref name="x"/>,
    /// <paramref name="y"/>), which stays under the cursor unless clamping at the edge of the
    /// drawing has to move it. A non-positive or non-finite factor leaves the viewport unchanged.
    /// </summary>
    public FieldViewport ZoomAt(double x, double y, double factor, double viewWidth, double viewHeight)
    {
        if (!(factor > 0) || double.IsInfinity(factor))
            return this;
        var scale = Math.Clamp(Scale * factor, MinScale, MaxScale);
        var ratio = scale / Scale;
        return new FieldViewport(scale, x - (x - OffsetX) * ratio, y - (y - OffsetY) * ratio)
            .ClampedTo(viewWidth, viewHeight);
    }

    /// <summary>Moves the zoomed drawing by (<paramref name="dx"/>, <paramref name="dy"/>) view pixels.</summary>
    public FieldViewport PanBy(double dx, double dy, double viewWidth, double viewHeight) =>
        new FieldViewport(Scale, OffsetX + dx, OffsetY + dy).ClampedTo(viewWidth, viewHeight);

    /// <summary>Keeps the drawing covering a view of the given size, e.g. after the view was resized.</summary>
    public FieldViewport ClampedTo(double viewWidth, double viewHeight) =>
        new(Scale, ClampOffset(OffsetX, viewWidth), ClampOffset(OffsetY, viewHeight));

    /// <summary>Where a point of the fitted view is drawn.</summary>
    public (double X, double Y) ToView(double x, double y) => (x * Scale + OffsetX, y * Scale + OffsetY);

    /// <summary>The point of the fitted view drawn at a view position.</summary>
    public (double X, double Y) FromView(double x, double y) => ((x - OffsetX) / Scale, (y - OffsetY) / Scale);

    private double ClampOffset(double offset, double extent) =>
        extent > 0 ? Math.Clamp(offset, Math.Min(0, extent * (MinScale - Scale)), 0) : 0;
}
