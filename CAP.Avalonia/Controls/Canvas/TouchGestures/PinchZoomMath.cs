using Avalonia;
using CAP.Avalonia.ViewModels.Canvas;

namespace CAP.Avalonia.Controls.Canvas.TouchGestures;

/// <summary>
/// Two-finger viewport math. The canvas point that was under the fingers' centroid when the
/// gesture began stays under the current centroid, so pinching zooms around the gesture centre
/// and moving both fingers pans — one formula covers pan, zoom and both at once.
/// </summary>
public static class PinchZoomMath
{
    /// <summary>Finger spreads below this (pixels) carry no usable scale information.</summary>
    public const double MinimumSpreadPixels = 1.0;

    /// <summary>
    /// The viewport for the current finger positions, relative to the gesture's start.
    /// </summary>
    /// <param name="start">Viewport when the second finger landed.</param>
    /// <param name="startCentroid">Screen centroid of the two fingers at the start.</param>
    /// <param name="startSpread">Screen distance between the two fingers at the start.</param>
    /// <param name="centroid">Current screen centroid.</param>
    /// <param name="spread">Current screen distance between the fingers.</param>
    public static CanvasViewport Apply(CanvasViewport start, Point startCentroid, double startSpread,
        Point centroid, double spread)
    {
        var zoom = ScaledZoom(start.Zoom, startSpread, spread);
        var anchor = start.ScreenToCanvas(startCentroid);
        return new CanvasViewport(zoom, centroid.X - anchor.X * zoom, centroid.Y - anchor.Y * zoom);
    }

    /// <summary>Zoom scaled by the spread ratio and clamped to <see cref="CanvasZoomLimits"/>.</summary>
    public static double ScaledZoom(double startZoom, double startSpread, double spread)
    {
        if (startSpread < MinimumSpreadPixels || spread < MinimumSpreadPixels)
            return startZoom;
        return Math.Clamp(startZoom * spread / startSpread, CanvasZoomLimits.Min, CanvasZoomLimits.Max);
    }

    /// <summary>Midpoint of two screen points.</summary>
    public static Point Centroid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    /// <summary>Distance between two screen points.</summary>
    public static double Spread(Point a, Point b) => Distance(a, b);

    /// <summary>Euclidean distance between two screen points.</summary>
    public static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
