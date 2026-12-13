using Avalonia;

namespace CAP.Avalonia.Controls.Canvas.TouchGestures;

/// <summary>
/// The canvas view transform: a screen point maps to the canvas as
/// <c>(screen - pan) / zoom</c>, the same convention as <see cref="DesignCanvas"/>.
/// </summary>
/// <param name="Zoom">Scale factor from canvas units to screen pixels.</param>
/// <param name="PanX">Horizontal screen offset of the canvas origin.</param>
/// <param name="PanY">Vertical screen offset of the canvas origin.</param>
public readonly record struct CanvasViewport(double Zoom, double PanX, double PanY)
{
    /// <summary>Converts a screen point into canvas coordinates.</summary>
    public Point ScreenToCanvas(Point screen) => new((screen.X - PanX) / Zoom, (screen.Y - PanY) / Zoom);

    /// <summary>Converts a canvas point into screen coordinates.</summary>
    public Point CanvasToScreen(Point canvas) => new(canvas.X * Zoom + PanX, canvas.Y * Zoom + PanY);
}
