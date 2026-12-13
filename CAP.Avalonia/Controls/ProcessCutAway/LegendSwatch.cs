using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>A legend chip of the cut-away: plain for sizes from the PDK, hatched for schematic ones.</summary>
public sealed class LegendSwatch : Control
{
    /// <summary>True for the schematic (hatched) chip.</summary>
    public static readonly StyledProperty<bool> HatchedProperty =
        AvaloniaProperty.Register<LegendSwatch, bool>(nameof(Hatched));

    private const double Corner = 3;

    static LegendSwatch() => AffectsRender<LegendSwatch>(HatchedProperty);

    /// <summary>True for the schematic (hatched) chip.</summary>
    public bool Hatched { get => GetValue(HatchedProperty); set => SetValue(HatchedProperty, value); }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var geometry = new RectangleGeometry(new Rect(Bounds.Size).Deflate(1), Corner, Corner);
        var paint = Hatched ? CutAwayPaint.Cladding : CutAwayPaint.Core;
        context.DrawGeometry(new SolidColorBrush(CutAwayPalette.Fill(paint, CutAwayFaceKind.Front, null, null)), null, geometry);
        if (Hatched)
            CutAwayPainter.Hatch(context, geometry, CutAwayPalette.Hatch);
    }
}
