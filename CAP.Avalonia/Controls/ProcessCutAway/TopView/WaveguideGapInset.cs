using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using CAP.Avalonia.Controls.ProcessCutAway;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;

namespace CAP.Avalonia.Controls.ProcessCutAway.TopView;

/// <summary>
/// Top view of two neighbouring waveguides at the process's minimum gap, true to scale. The
/// handle on the lower guide drags the gap. When the process declares no gap, the lower guide is
/// drawn dashed at a schematic distance and labelled, and the first drag declares the value.
/// </summary>
public sealed class WaveguideGapInset : TopViewInsetBase
{
    private const double Pad = 12;
    private const double FillFraction = 0.42;
    private const double MinGuidePx = 5;
    private const double HandleInsetPx = 28;
    private const double DimensionInsetPx = 10;
    private const double PillGapPx = 10;
    private const double FallbackWidthUm = 0.5;

    private double _gapTop;
    private double _guideTop;

    /// <inheritdoc/>
    protected override string PartId => StackPartIds.Rules;

    /// <inheritdoc/>
    protected override (double, IReadOnlyList<InsetHandle>) Arrange(ProcessCutAwayViewModel editor, Size size, double? frozenScale)
    {
        var width = GuideWidth(editor);
        var gap = editor.ValueOf(ProcessValueField.MinSpacingUm) ?? width;
        var scale = frozenScale ?? Math.Max(MinGuidePx / width, (size.Height - 2 * Pad) * FillFraction / (2 * width + gap));
        var total = (2 * width + gap) * scale;
        _guideTop = Math.Max(Pad, (size.Height - total) / 2);
        _gapTop = _guideTop + width * scale;
        var lowerTop = _gapTop + gap * scale;
        return (scale, new[] { new InsetHandle(ProcessValueField.MinSpacingUm, new Point(size.Width - Pad - HandleInsetPx, lowerTop), true) });
    }

    /// <inheritdoc/>
    protected override void Paint(DrawingContext context, CutAwayPainter painter, ProcessCutAwayViewModel editor, InsetHandle? active, bool dragging)
    {
        var width = GuideWidth(editor) * Scale;
        var declared = editor.ValueOf(ProcessValueField.MinSpacingUm);
        var gap = (declared ?? GuideWidth(editor)) * Scale;
        var fill = new SolidColorBrush(CutAwayPalette.Fill(CutAwayPaint.Core, CutAwayFaceKind.Top, editor.Scene.CoreMaterial, null));
        var upper = new Rect(Pad, _guideTop, Bounds.Width - 2 * Pad, width);
        var lower = new Rect(Pad, _gapTop + gap, Bounds.Width - 2 * Pad, width);
        context.DrawRectangle(fill, null, upper);
        if (declared == null)
            context.DrawRectangle(null, new Pen(fill, 1.2, new DashStyle(new double[] { 4, 3 }, 0)), lower);
        else
            context.DrawRectangle(fill, null, lower);

        var x = Pad + DimensionInsetPx;
        painter.Dimension(context, new Point(x, _gapTop), new Point(x, _gapTop + gap), true, painter.TextSecondary);
        var text = declared is { } value
            ? ProcessValueEditor.Format(ProcessValueField.MinSpacingUm, value) + " µm"
            : StackPartTexts.T("Value.NotSpecified");
        painter.PillFromLeft(context, new Point(x + PillGapPx, _gapTop + gap / 2), text,
            active != null && dragging ? painter.Accent : null, declared == null ? painter.TextSecondary : null);
    }

    /// <inheritdoc/>
    protected override double ValueAt(InsetHandle handle, Point point) =>
        (point.Y - _gapTop) / Math.Max(Scale, double.Epsilon);

    private static double GuideWidth(ProcessCutAwayViewModel editor) =>
        editor.ValueOf(ProcessValueField.WidthUm) is { } w && w > 0 ? w : FallbackWidthUm;
}
