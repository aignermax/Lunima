using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AnimCanvas = global::Avalonia.Controls.Canvas;

namespace CAP.Avalonia.Controls.HelpAnimations;

/// <summary>
/// Looping diagram of the FDTD field-view help (#1682): two copies of a 90° bend. Left,
/// the time animation — a wave packet of alternating crests (orange) and troughs (blue)
/// runs through the bend. Right, the |E|² heat map — the same light leaves a glowing
/// trail where it has been, which is what the steady-state map shows. A pure function of
/// <see cref="HelpAnimationBase.Progress"/>; the last frame keeps the fully lit bend.
/// Captions live in the flyout, not in this control.
/// </summary>
public class FieldViewHelpAnimation : HelpAnimationBase
{
    /// <summary>Width of the coordinate space the control draws in.</summary>
    public const double SceneWidth = 336;

    /// <summary>Height of the coordinate space the control draws in.</summary>
    public const double SceneHeight = 104;

    /// <summary>Loop positions of the showcase phases: entering, in the bend, through.</summary>
    public static readonly double[] ShowcasePhases = { 0.3, 0.6, 1.0 };

    /// <summary>Number of crest/trough dots in the wave packet.</summary>
    public const int PacketDots = 6;

    private const double PacketSpacing = 0.045;
    private const double DotDiameter = 8;
    private const double TrailThickness = 7;
    private const int ArcSamples = 16;
    private const int TrailSamples = 40;

    private static readonly Points LeftTrack = BuildTrack(12, 120, 34);
    private static readonly Points RightTrack = BuildTrack(180, 288, 34);

    private static readonly IBrush TrackBrush = new ImmutableSolidColorBrush(0xFF4D4D4D);
    private static readonly IBrush CrestBrush = new ImmutableSolidColorBrush(0xFFFFB14A);
    private static readonly IBrush TroughBrush = new ImmutableSolidColorBrush(0xFF5AAAFF);
    private static readonly IBrush TrailBrush = new ImmutableSolidColorBrush(0xFFF0782A);

    private readonly Ellipse[] _packet;
    private readonly Polyline _trail;

    /// <summary>Builds both bends, the wave packet and the heat-map trail.</summary>
    public FieldViewHelpAnimation()
    {
        var canvas = new AnimCanvas { Width = SceneWidth, Height = SceneHeight, IsHitTestVisible = false };
        canvas.Children.Add(CreateTrack(LeftTrack));
        canvas.Children.Add(CreateTrack(RightTrack));
        canvas.Children.Add(new Line { StartPoint = new Point(15, 5), EndPoint = new Point(15, 35), Stroke = CrestBrush, StrokeThickness = 2 });
        canvas.Children.Add(new Line { StartPoint = new Point(104, 90), EndPoint = new Point(136, 90), Stroke = Brushes.Cyan, StrokeThickness = 2 });

        _trail = new Polyline
        {
            Stroke = TrailBrush, StrokeThickness = TrailThickness, Opacity = 0.85,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, IsHitTestVisible = false,
        };
        canvas.Children.Add(_trail);

        _packet = Enumerable.Range(0, PacketDots)
            .Select(i => new Ellipse
            {
                Width = DotDiameter, Height = DotDiameter, IsHitTestVisible = false,
                Fill = i % 2 == 0 ? CrestBrush : TroughBrush,
            })
            .ToArray();
        canvas.Children.AddRange(_packet);

        Content = canvas;
        RenderFrame(0);
    }

    /// <summary>Track fraction of packet dot <paramref name="index"/> at a loop position (may lie outside 0…1).</summary>
    public static double PacketFractionAt(double progress, int index) =>
        progress * (1 + PacketDots * PacketSpacing) - index * PacketSpacing;

    /// <summary>Fraction of the right bend the |E|² trail has lit at a loop position.</summary>
    public static double TrailFractionAt(double progress) => Math.Clamp(progress, 0, 1);

    /// <inheritdoc/>
    protected override void RenderFrame(double progress)
    {
        for (int i = 0; i < _packet.Length; i++)
        {
            var fraction = PacketFractionAt(progress, i);
            var dot = _packet[i];
            dot.IsVisible = fraction is > 0 and < 1;
            var position = PolylineInterpolation.PointAt(LeftTrack, fraction);
            AnimCanvas.SetLeft(dot, position.X - DotDiameter / 2);
            AnimCanvas.SetTop(dot, position.Y - DotDiameter / 2);
        }
        _trail.Points = TrailPoints(TrailFractionAt(progress));
    }

    private static Points TrailPoints(double fraction)
    {
        var points = new Points();
        if (fraction <= 0)
            return points;
        for (int i = 0; i <= TrailSamples; i++)
            points.Add(PolylineInterpolation.PointAt(RightTrack, fraction * i / TrailSamples));
        return points;
    }

    /// <summary>Straight in at y = 20 to the corner, a quarter arc of <paramref name="radiusPx"/>, straight down.</summary>
    private static Points BuildTrack(double startX, double cornerX, double radiusPx)
    {
        const double y = 20;
        const double bottom = 98;
        var points = new Points { new(startX, y), new(cornerX - radiusPx, y) };
        for (int i = 1; i <= ArcSamples; i++)
        {
            double a = Math.PI / 2 * i / ArcSamples;
            points.Add(new Point(cornerX - radiusPx + radiusPx * Math.Sin(a), y + radiusPx - radiusPx * Math.Cos(a)));
        }
        points.Add(new Point(cornerX, bottom));
        return points;
    }

    private static Polyline CreateTrack(Points points) => new()
    {
        Points = points, Stroke = TrackBrush, StrokeThickness = 3,
        StrokeLineCap = PenLineCap.Round, IsHitTestVisible = false,
    };
}
