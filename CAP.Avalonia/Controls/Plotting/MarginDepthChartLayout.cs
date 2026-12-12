using Avalonia;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;

namespace CAP.Avalonia.Controls.Plotting;

/// <summary>
/// Pixel geometry of the margin-over-depth chart, shared by drawing and hit testing so a point
/// is always clicked where it is drawn. Depths are evenly spaced columns; outputs of one depth
/// spread horizontally inside their column so equal margins stay countable.
/// </summary>
internal sealed class MarginDepthChartLayout
{
    /// <summary>Room left of the plot for the value tick labels.</summary>
    internal const double LeftGutter = 40;

    /// <summary>Room right of the plot.</summary>
    internal const double RightGutter = 12;

    /// <summary>Room above the plot for the unit and the first-failure label.</summary>
    internal const double TopGutter = 20;

    /// <summary>Room below the plot for the depth ticks and the axis title.</summary>
    internal const double BottomGutter = 38;

    /// <summary>Radius of one output's dot.</summary>
    internal const double PointRadius = 4;

    private const double MaximumPointSpacing = 9;
    private const double ColumnSpreadFraction = 0.6;

    /// <summary>Lays out <paramref name="model"/> in a control of <paramref name="size"/>.</summary>
    internal MarginDepthChartLayout(MarginDepthChartModel model, Size size)
    {
        Model = model;
        Plot = new Rect(LeftGutter, TopGutter,
            Math.Max(0, size.Width - LeftGutter - RightGutter), Math.Max(0, size.Height - TopGutter - BottomGutter));
    }

    /// <summary>The chart data.</summary>
    internal MarginDepthChartModel Model { get; }

    /// <summary>The plot area inside the gutters.</summary>
    internal Rect Plot { get; }

    /// <summary>Width of one depth column.</summary>
    internal double ColumnWidth => Plot.Width / Model.MaxDepth;

    /// <summary>Horizontal centre of a depth column.</summary>
    internal double X(int depth) => Plot.Left + (depth - 0.5) * ColumnWidth;

    /// <summary>Vertical position of a margin in dB.</summary>
    internal double Y(double marginDb) =>
        Plot.Bottom - (marginDb - Model.MinimumDb) / (Model.MaximumDb - Model.MinimumDb) * Plot.Height;

    /// <summary>Where an output's dot is drawn.</summary>
    internal Point Position(MarginDepthPoint point)
    {
        var spacing = point.SpreadCount <= 1 ? 0
            : Math.Min(MaximumPointSpacing, ColumnWidth * ColumnSpreadFraction / (point.SpreadCount - 1));
        var offset = (point.SpreadIndex - (point.SpreadCount - 1) / 2.0) * spacing;
        return new Point(X(point.Depth) + offset, Y(point.PlotMarginDb));
    }

    /// <summary>The output whose dot is nearest to <paramref name="pointer"/> within <paramref name="tolerance"/> px.</summary>
    internal MarginDepthPoint? HitTest(Point pointer, double tolerance)
    {
        MarginDepthPoint? nearest = null;
        var best = tolerance * tolerance;
        foreach (var point in Model.Points)
        {
            var delta = Position(point) - pointer;
            var distance = delta.X * delta.X + delta.Y * delta.Y;
            if (distance > best) continue;
            best = distance;
            nearest = point;
        }
        return nearest;
    }
}
