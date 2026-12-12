using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;

namespace CAP.Avalonia.Controls.Plotting;

/// <summary>Theme brushes and type the chart draws with, resolved from the design tokens.</summary>
internal sealed record MarginDepthChartPalette(IBrush Text, IBrush Muted, IBrush Grid, IBrush Axis, IBrush Fail,
    IBrush FailZone, IBrush Pass, IBrush Surface, IBrush Highlight, Typeface Typeface, double FontSize);

/// <summary>Localized texts drawn inside the chart.</summary>
internal sealed record MarginDepthChartLabels(string DepthAxis, string FirstFailure);

/// <summary>
/// Draws the margin-over-depth chart: a tinted fail zone below the dashed 0 dB threshold, value
/// and depth axes, the first failing depth, a trend line through the lowest margin per depth and
/// one dot per gate output (red fails, green passes), with the weakest output named.
/// </summary>
internal sealed class MarginDepthChartRenderer(DrawingContext context, MarginDepthChartLayout layout,
    MarginDepthChartPalette palette, MarginDepthChartLabels labels)
{
    private const double TickLabelGap = 6;
    private const double LabelPadding = 3;
    private const double RingRadius = 7.5;
    private const double MinimumDepthLabelSpacing = 24;
    private static readonly DashStyle Dashed = new([4, 3], 0);

    private MarginDepthChartModel Model => layout.Model;
    private Rect Plot => layout.Plot;

    /// <summary>Draws every layer back to front; <paramref name="highlighted"/> gets an accent ring.</summary>
    internal void Render(string? highlighted)
    {
        if (Plot.Width <= 0 || Plot.Height <= 0) return;
        DrawFailZone();
        DrawValueAxis();
        DrawDepthAxis();
        DrawFirstFailure();
        DrawThreshold();
        DrawTrend();
        DrawPoints(highlighted);
        DrawWeakestLabel();
    }

    private void DrawFailZone()
    {
        var zero = layout.Y(0);
        if (zero < Plot.Bottom)
            context.FillRectangle(palette.FailZone, new Rect(Plot.Left, zero, Plot.Width, Plot.Bottom - zero));
    }

    private void DrawValueAxis()
    {
        var grid = new Pen(palette.Grid, 1);
        foreach (var tick in Model.Ticks)
        {
            var y = Math.Round(layout.Y(tick)) + 0.5;
            if (tick != 0) context.DrawLine(grid, new Point(Plot.Left, y), new Point(Plot.Right, y));
            var text = Text(tick.ToString("+0;−0;0", CultureInfo.InvariantCulture), palette.Muted);
            context.DrawText(text, new Point(Plot.Left - TickLabelGap - text.Width, y - text.Height / 2));
        }
        var unit = Text("dB", palette.Muted);
        context.DrawText(unit, new Point(Plot.Left - TickLabelGap - unit.Width, Plot.Top - unit.Height - LabelPadding));
    }

    private void DrawDepthAxis()
    {
        context.DrawLine(new Pen(palette.Axis, 1), new Point(Plot.Left, Plot.Bottom + 0.5), new Point(Plot.Right, Plot.Bottom + 0.5));
        var every = Math.Max(1, (int)Math.Ceiling(MinimumDepthLabelSpacing / Math.Max(1, layout.ColumnWidth)));
        for (var depth = 1; depth <= Model.MaxDepth; depth++)
        {
            if ((depth - 1) % every != 0) continue;
            var text = Text(depth.ToString(CultureInfo.InvariantCulture), palette.Muted);
            context.DrawText(text, new Point(layout.X(depth) - text.Width / 2, Plot.Bottom + LabelPadding));
        }
        var title = Text(labels.DepthAxis, palette.Muted);
        context.DrawText(title, new Point(Plot.Center.X - title.Width / 2, Plot.Bottom + MarginDepthChartLayout.BottomGutter - title.Height));
    }

    private void DrawFirstFailure()
    {
        if (Model.FirstFailureDepth is not { } depth) return;
        var x = Math.Round(layout.X(depth)) + 0.5;
        context.DrawLine(new Pen(palette.Fail, 1, Dashed), new Point(x, Plot.Top), new Point(x, Plot.Bottom));
        var text = Text(labels.FirstFailure, palette.Fail);
        var left = Math.Clamp(x - text.Width / 2, Plot.Left, Math.Max(Plot.Left, Plot.Right - text.Width));
        context.DrawText(text, new Point(left, Plot.Top - text.Height - LabelPadding));
    }

    private void DrawThreshold()
    {
        var y = Math.Round(layout.Y(0)) + 0.5;
        context.DrawLine(new Pen(palette.Text, 1.5, Dashed), new Point(Plot.Left, y), new Point(Plot.Right, y));
    }

    private void DrawTrend()
    {
        if (Model.WorstPerDepth.Count < 2) return;
        var pen = new Pen(palette.Muted, 1.5);
        var points = Model.WorstPerDepth.Select(d => new Point(layout.X(d.Depth), layout.Y(d.PlotMarginDb))).ToArray();
        for (var i = 1; i < points.Length; i++) context.DrawLine(pen, points[i - 1], points[i]);
    }

    private void DrawPoints(string? highlighted)
    {
        var outline = new Pen(palette.Surface, 1);
        foreach (var point in Model.Points)
            context.DrawEllipse(point.Failed ? palette.Fail : palette.Pass, outline, layout.Position(point),
                MarginDepthChartLayout.PointRadius, MarginDepthChartLayout.PointRadius);
        Ring(Model.WeakestOutput, new Pen(palette.Text, 1.5));
        if (highlighted != null) Ring(highlighted, new Pen(palette.Highlight, 2));
    }

    private void Ring(string output, IPen pen)
    {
        if (Model.Points.FirstOrDefault(p => p.Output == output) is { } point)
            context.DrawEllipse(null, pen, layout.Position(point), RingRadius, RingRadius);
    }

    private void DrawWeakestLabel()
    {
        if (Model.Points.FirstOrDefault(p => p.Output == Model.WeakestOutput) is not { } weakest) return;
        var center = layout.Position(weakest);
        var text = Text(weakest.Output, palette.Text);
        var right = center.X + RingRadius + LabelPadding;
        var left = right + text.Width <= Plot.Right ? right : center.X - RingRadius - LabelPadding - text.Width;
        var top = Math.Clamp(center.Y - text.Height / 2, Plot.Top, Plot.Bottom - text.Height);
        context.FillRectangle(palette.Surface, new Rect(left - 2, top, text.Width + 4, text.Height), 3);
        context.DrawText(text, new Point(left, top));
    }

    private FormattedText Text(string value, IBrush brush) => new(value, CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight, palette.Typeface, palette.FontSize, brush);
}
