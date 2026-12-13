using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.Setup;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>Draws solver setup on the field's shared micrometre transform.</summary>
internal static class FdtdSetupDrawing
{
    private static readonly IBrush PmlBrush = new SolidColorBrush(Color.FromArgb(65, 183, 142, 230));
    private static readonly IPen CellPen = new Pen(Brushes.MediumPurple, 1);
    private static readonly IPen SourcePen = new Pen(Brushes.Orange, 2);
    private static readonly IPen MonitorPen = new Pen(Brushes.Cyan, 1.5);
    private const double ArrowLength = 24;
    private const double ArrowHead = 6;

    public static void Draw(DrawingContext context, FdtdFieldViewTransform transform, FdtdSetup setup)
    {
        var lo = setup.CellMin;
        var hi = setup.CellMax;
        var pml = setup.Pml;
        var cell = Rectangle(transform, lo[0], lo[1], hi[0], hi[1]);
        context.DrawRectangle(null, CellPen, cell);
        context.FillRectangle(PmlBrush, Rectangle(transform, lo[0], lo[1], lo[0] + pml[0][0], hi[1]));
        context.FillRectangle(PmlBrush, Rectangle(transform, hi[0] - pml[0][1], lo[1], hi[0], hi[1]));
        context.FillRectangle(PmlBrush, Rectangle(transform, lo[0] + pml[0][0], lo[1], hi[0] - pml[0][1], lo[1] + pml[1][0]));
        context.FillRectangle(PmlBrush, Rectangle(transform, lo[0] + pml[0][0], hi[1] - pml[1][1], hi[0] - pml[0][1], hi[1]));
        Label(context, "PML", cell.TopLeft + new Vector(5, 3), Brushes.MediumPurple);
        using (context.PushClip(cell))
        {
            foreach (var plane in setup.Monitors) DrawPlane(context, transform, plane, false);
            foreach (var plane in setup.Sources) DrawPlane(context, transform, plane, true);
        }
    }

    private static void DrawPlane(DrawingContext context, FdtdFieldViewTransform transform, FdtdSetupPlane plane, bool source)
    {
        var c = plane.Center;
        var size = plane.Size;
        var a = PointAt(transform, c[0] - size[0] / 2, c[1] - size[1] / 2);
        var b = PointAt(transform, c[0] + size[0] / 2, c[1] + size[1] / 2);
        var pen = source ? SourcePen : MonitorPen;
        context.DrawLine(pen, a, b);
        Label(context, plane.Port, (source ? b : a) + new Vector(5, source ? -18 : 3), pen.Brush!);
        if (!source) return;
        var start = PointAt(transform, c[0], c[1]);
        var direction = new Vector(plane.Direction[0], -plane.Direction[1]);
        var end = start + direction * ArrowLength;
        var normal = new Vector(-direction.Y, direction.X);
        context.DrawLine(pen, start, end);
        context.DrawLine(pen, end, end - direction * ArrowHead + normal * ArrowHead);
        context.DrawLine(pen, end, end - direction * ArrowHead - normal * ArrowHead);
    }

    private static void Label(DrawingContext context, string label, Point position, IBrush brush) =>
        context.DrawText(new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 12, brush), position);

    private static Point PointAt(FdtdFieldViewTransform transform, double x, double y)
    {
        var point = transform.ToView(x, y);
        return new Point(point.X, point.Y);
    }

    private static Rect Rectangle(FdtdFieldViewTransform transform, double x0, double y0, double x1, double y1) =>
        new(PointAt(transform, x0, y1), PointAt(transform, x1, y0));
}
