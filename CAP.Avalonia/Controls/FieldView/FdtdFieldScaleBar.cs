using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Colour scale under the field view: a gradient bar built from the very ramp
/// <see cref="FdtdFieldColorMap"/> paints the map with (|E|² fire ramp, or the diverging
/// ramp of the signed animation), so the legend can never drift from the picture.
/// </summary>
public sealed class FdtdFieldScaleBar : Control
{
    /// <summary>True for the signed (−max…+max) animation ramp, false for the |E|² ramp.</summary>
    public static readonly StyledProperty<bool> SignedProperty =
        AvaloniaProperty.Register<FdtdFieldScaleBar, bool>(nameof(Signed));

    private const double CornerRadius = 2;

    static FdtdFieldScaleBar()
    {
        AffectsRender<FdtdFieldScaleBar>(SignedProperty);
    }

    /// <inheritdoc cref="SignedProperty"/>
    public bool Signed
    {
        get => GetValue(SignedProperty);
        set => SetValue(SignedProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        };
        foreach (var (t, r, g, b) in FdtdFieldColorMap.Stops(Signed))
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(r, g, b), t));
        context.DrawRectangle(brush, null, new Rect(Bounds.Size), CornerRadius, CornerRadius);
    }
}
