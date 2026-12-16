using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AnimCanvas = global::Avalonia.Controls.Canvas;

namespace CAP.Avalonia.Controls.HelpAnimations;

/// <summary>
/// Self-contained scene of the Link tab help flyout: the optical power staircase of a link.
/// A marker leaves the laser at the launch level and steps down at every element — coupler,
/// modulator, waveguide, chiplet edge link — to the detector. The dashed line is the power the
/// receiver needs for the target BER; once the marker arrives, the remaining gap lights up as
/// the link margin. Levels are illustrative dBm values of a typical chiplet link, drawn in the
/// flyout's fixed 380×120 coordinate space.
/// </summary>
public class LinkBudgetStaircaseAnimation : HelpAnimationBase
{
    /// <summary>Power after each stage in dBm: laser, coupler, modulator, waveguide, chiplet link (detector input).</summary>
    internal static readonly double[] StageLevelsDbm = { 3.0, -2.2, -2.8, -3.0, -9.2 };

    /// <summary>Received power the detector needs for the target BER, in dBm.</summary>
    internal const double RequiredLevelDbm = -14.5;

    private const double TopDbm = 5;
    private const double BottomDbm = -17;
    private const double PlotTopY = 10;
    private const double PlotBottomY = 104;
    private const double FirstStageX = 24;
    private const double StageSpacingX = 66;
    private const double MarginX = 352;
    private const double MarkerDiameter = 9;
    private const double ArrivalProgress = 0.8;

    private static readonly IBrush GhostBrush = new ImmutableSolidColorBrush(0x554FC3F7);
    private static readonly IBrush TraceBrush = new ImmutableSolidColorBrush(0xFF4FC3F7);
    private static readonly IBrush MarkerBrush = new ImmutableSolidColorBrush(0xFFFFD54F);
    private static readonly IBrush RequiredBrush = new ImmutableSolidColorBrush(0xFFEF5350);
    private static readonly IBrush MarginBrush = new ImmutableSolidColorBrush(0xFF66BB6A);

    private readonly IReadOnlyList<Point> _staircase = BuildStaircase();
    private readonly Polyline _trace;
    private readonly Ellipse _marker;
    private readonly Line _margin;

    /// <summary>Loop positions worth a screenshot: mid-staircase and the margin shown at the detector.</summary>
    public static double[] ShowcasePhases { get; } = { 0.45, 0.95 };

    /// <summary>Builds the ghost staircase, the required-power line and the animated trace, marker and margin.</summary>
    public LinkBudgetStaircaseAnimation()
    {
        _trace = new Polyline { Stroke = TraceBrush, StrokeThickness = 2.5, IsHitTestVisible = false };
        _marker = new Ellipse { Fill = MarkerBrush, Width = MarkerDiameter, Height = MarkerDiameter, IsHitTestVisible = false };
        _margin = new Line
        {
            StartPoint = new Point(MarginX, Y(StageLevelsDbm[^1])),
            EndPoint = new Point(MarginX, Y(RequiredLevelDbm)),
            Stroke = MarginBrush,
            StrokeThickness = 4,
            IsHitTestVisible = false,
        };
        var canvas = new AnimCanvas { IsHitTestVisible = false };
        canvas.Children.Add(new Polyline { Points = new Points(_staircase), Stroke = GhostBrush, StrokeThickness = 1.5 });
        canvas.Children.Add(RequiredLine());
        canvas.Children.Add(_trace);
        canvas.Children.Add(_margin);
        canvas.Children.Add(_marker);
        Content = canvas;
    }

    /// <inheritdoc/>
    protected override void RenderFrame(double progress)
    {
        double travel = Ramp(progress, 0, ArrivalProgress);
        var position = PolylineInterpolation.PointAt(_staircase, travel);
        _trace.Points = new Points(TracePrefix(travel, position));
        AnimCanvas.SetLeft(_marker, position.X - MarkerDiameter / 2);
        AnimCanvas.SetTop(_marker, position.Y - MarkerDiameter / 2);
        _margin.Opacity = Ramp(progress, ArrivalProgress, 1);
    }

    /// <summary>Margin the scene shows at the detector, in dB.</summary>
    internal static double MarginDb => StageLevelsDbm[^1] - RequiredLevelDbm;

    private List<Point> TracePrefix(double travel, Point position)
    {
        var prefix = new List<Point> { _staircase[0] };
        for (int i = 1; i < _staircase.Count; i++)
        {
            if (FractionAt(i) > travel) break;
            prefix.Add(_staircase[i]);
        }
        prefix.Add(position);
        return prefix;
    }

    private double FractionAt(int index)
    {
        double total = Length(_staircase.Count - 1);
        return total <= 0 ? 0 : Length(index) / total;
    }

    private double Length(int lastIndex) => Enumerable.Range(1, lastIndex)
        .Sum(i => Math.Abs(_staircase[i].X - _staircase[i - 1].X) + Math.Abs(_staircase[i].Y - _staircase[i - 1].Y));

    private static IReadOnlyList<Point> BuildStaircase()
    {
        var points = new List<Point> { new(FirstStageX, Y(StageLevelsDbm[0])) };
        for (int i = 1; i < StageLevelsDbm.Length; i++)
        {
            double x = FirstStageX + StageSpacingX * i;
            points.Add(new Point(x, Y(StageLevelsDbm[i - 1])));
            points.Add(new Point(x, Y(StageLevelsDbm[i])));
        }
        points.Add(new Point(MarginX, Y(StageLevelsDbm[^1])));
        return points;
    }

    private static Line RequiredLine() => new()
    {
        StartPoint = new Point(FirstStageX, Y(RequiredLevelDbm)),
        EndPoint = new Point(MarginX + MarkerDiameter, Y(RequiredLevelDbm)),
        Stroke = RequiredBrush,
        StrokeThickness = 1.5,
        StrokeDashArray = new global::Avalonia.Collections.AvaloniaList<double> { 4, 3 },
        IsHitTestVisible = false,
    };

    private static double Y(double dbm) => PlotTopY + (TopDbm - dbm) / (TopDbm - BottomDbm) * (PlotBottomY - PlotTopY);
}
