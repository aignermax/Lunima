using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// The colour chip of a part in the parts list: the same fill and hatching as in the drawing, so a
/// row and its block are recognisably the same thing. Rules and other layers get an outline only.
/// </summary>
public sealed class PartSwatch : Control
{
    /// <summary>The part.</summary>
    public static readonly StyledProperty<StackPart?> PartProperty =
        AvaloniaProperty.Register<PartSwatch, StackPart?>(nameof(Part));

    /// <summary>The scene the part belongs to, for its materials.</summary>
    public static readonly StyledProperty<ProcessStackScene?> SceneProperty =
        AvaloniaProperty.Register<PartSwatch, ProcessStackScene?>(nameof(Scene));

    private const double Corner = 3;

    static PartSwatch() => AffectsRender<PartSwatch>(PartProperty, SceneProperty);

    /// <summary>The part.</summary>
    public StackPart? Part { get => GetValue(PartProperty); set => SetValue(PartProperty, value); }

    /// <summary>The scene the part belongs to.</summary>
    public ProcessStackScene? Scene { get => GetValue(SceneProperty); set => SetValue(SceneProperty, value); }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Part is not { } part)
            return;
        var rect = new Rect(Bounds.Size).Deflate(1);
        var paint = PaintOf(part, Scene);
        if (paint == null)
        {
            var outline = this.TryFindResource("Brush.Border.Strong", out var b) && b is IBrush brush ? brush : Brushes.Gray;
            context.DrawRectangle(null, new Pen(outline, 1.2, new DashStyle(new double[] { 2, 2 }, 0)), rect, Corner, Corner);
            return;
        }
        var fill = CutAwayPalette.Fill(paint.Value, CutAwayFaceKind.Front, Scene?.CoreMaterial, Scene?.CladdingMaterial);
        var geometry = new RectangleGeometry(rect, Corner, Corner);
        context.DrawGeometry(new SolidColorBrush(fill), null, geometry);
        if (part.IsSchematic || paint == CutAwayPaint.Trench)
            CutAwayPainter.Hatch(context, geometry, CutAwayPalette.Hatch);
    }

    /// <summary>The fill the drawing uses for <paramref name="part"/>, or null when it is not drawn as material.</summary>
    public static CutAwayPaint? PaintOf(StackPart part, ProcessStackScene? scene) => part.Kind switch
    {
        StackPartKind.Substrate => CutAwayPaint.Substrate,
        StackPartKind.LowerCladding => CutAwayPaint.Cladding,
        StackPartKind.UpperCladding => CutAwayPaint.Glass,
        StackPartKind.Waveguide => CutAwayPaint.Core,
        StackPartKind.Metal => scene?.Metals.FirstOrDefault(m => m.Id == part.Id)?.IsHeater == true ? CutAwayPaint.Heater : CutAwayPaint.Metal,
        StackPartKind.Band => scene?.Bands.FirstOrDefault(b => b.Id == part.Id)?.Role switch
        {
            WaveguideCompanionRole.KeepOut => CutAwayPaint.KeepOut,
            WaveguideCompanionRole.Cladding => CutAwayPaint.CladdingBand,
            _ => CutAwayPaint.Trench,
        },
        _ => null,
    };
}
