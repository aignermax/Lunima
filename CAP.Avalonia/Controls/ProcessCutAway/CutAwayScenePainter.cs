using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>What the cut-away shows besides the geometry: hover, selection, handles, the light's phase.</summary>
/// <param name="HoveredPartId">Part under the pointer or hovered in the list.</param>
/// <param name="SelectedPartId">Selected part.</param>
/// <param name="ActiveHandle">Handle under the pointer or being dragged.</param>
/// <param name="Dragging">True while the active handle is dragged.</param>
/// <param name="GlowPhase">Phase of the light animation, 0 to 1.</param>
public sealed record CutAwayViewState(
    string? HoveredPartId, string? SelectedPartId, CutAwayHandle? ActiveHandle, bool Dragging, double GlowPhase);

/// <summary>
/// Paints a laid-out cut-away: shaded material blocks back to front, hatching on schematic parts,
/// the light glowing in the core and travelling along it, dimension values, part names and the
/// drag handles with their live readout.
/// </summary>
public sealed class CutAwayScenePainter
{
    private const double LiftPx = 26;
    private const double PillGapPx = 20;
    private const double MinPulseRadiusPx = 4;
    private readonly CutAwayPainter _painter;

    /// <summary>Creates the scene painter over shared primitives.</summary>
    public CutAwayScenePainter(CutAwayPainter painter) => _painter = painter;

    /// <summary>Paints <paramref name="geometry"/> of <paramref name="scene"/>.</summary>
    public void Paint(DrawingContext context, CutAwayGeometry geometry, ProcessStackScene scene, CutAwayViewState state)
    {
        foreach (var face in geometry.Faces)
            PaintFace(context, face, scene, state);
        PaintMinWidthGhost(context, geometry);
        PaintLight(context, geometry, state.GlowPhase);
        PaintDimensions(context, geometry, scene, state);
        PaintLabels(context, geometry, scene);
        foreach (var handle in geometry.Handles)
            _painter.Handle(context, handle.Center, handle.Vertical, handle.Field == state.ActiveHandle?.Field);
    }

    /// <summary>The readout next to the active handle: the live value while dragging, a hint while hovering.</summary>
    public void PaintHandleReadout(DrawingContext context, CutAwayHandle handle, bool dragging, string text, bool atLimit)
    {
        var offset = handle.Vertical ? new Vector(0, -PillGapPx) : new Vector(PillGapPx * 2.2, 0);
        _painter.Pill(context, handle.Center + offset, text, dragging ? atLimit ? _painter.Warning : _painter.Accent : null);
    }

    private void PaintFace(DrawingContext context, CutAwayFace face, ProcessStackScene scene, CutAwayViewState state)
    {
        if (face.Reveal <= 0)
            return;
        var eased = 1 - Math.Pow(1 - face.Reveal, 3);
        using var lift = context.PushTransform(Matrix.CreateTranslation(0, -(1 - eased) * LiftPx));
        using var opacity = context.PushOpacity(eased);
        var geometry = CutAwayPainter.Polygon(face.Points);
        var fill = CutAwayPalette.Fill(face.Paint, face.Kind, scene.CoreMaterial, scene.CladdingMaterial);
        context.DrawGeometry(new SolidColorBrush(fill), null, geometry);
        if (face.Hatched)
            CutAwayPainter.Hatch(context, geometry, CutAwayPalette.Hatch);
        if (face.Paint == CutAwayPaint.KeepOut)
            context.DrawGeometry(null, new Pen(_painter.Danger, 1, new DashStyle(new double[] { 3, 3 }, 0)), geometry);
        if (face.PartId == state.HoveredPartId)
            context.DrawGeometry(new SolidColorBrush(CutAwayPalette.HoverWash), new Pen(new SolidColorBrush(CutAwayPalette.HoverOutline), 1.2), geometry);
        if (face.PartId == state.SelectedPartId)
            context.DrawGeometry(null, new Pen(_painter.Accent, 2), geometry);
    }

    private void PaintMinWidthGhost(DrawingContext context, CutAwayGeometry geometry)
    {
        if (geometry.MinWidthGhost is not { } ghost)
            return;
        context.DrawRectangle(null, new Pen(_painter.Warning, 1, new DashStyle(new double[] { 2, 2 }, 0)), ghost);
    }

    private static void PaintLight(DrawingContext context, CutAwayGeometry geometry, double phase)
    {
        if (geometry.GlowReveal <= 0)
            return;
        var core = geometry.CoreFront;
        var breathe = 0.8 + 0.2 * Math.Sin(2 * Math.PI * phase);
        using (context.PushOpacity(geometry.GlowReveal * breathe))
            context.DrawEllipse(GlowBrush(), null, core.Center, core.Width * 0.65, core.Height * 0.95);

        var (front, back) = geometry.CoreTopCenterline;
        var at = front + (back - front) * phase;
        var radius = Math.Max(MinPulseRadiusPx, core.Width * 0.3);
        using (context.PushOpacity(geometry.GlowReveal * Math.Sin(Math.PI * phase)))
            context.DrawEllipse(GlowBrush(), null, at, radius, radius * 0.6);
    }

    private static IBrush GlowBrush() => new RadialGradientBrush
    {
        GradientStops = { new GradientStop(CutAwayPalette.GlowCenter, 0), new GradientStop(CutAwayPalette.GlowRim, 1) },
    };

    private void PaintDimensions(DrawingContext context, CutAwayGeometry geometry, ProcessStackScene scene, CutAwayViewState state)
    {
        var dragged = state.Dragging ? state.ActiveHandle?.Field : null;
        foreach (var dimension in geometry.Dimensions)
        {
            var value = dimension.Field == ProcessValueField.CoreThicknessNm ? scene.CoreThicknessNm : scene.Waveguide.WidthUm;
            if (dimension.Field == ProcessValueField.WidthUm && scene.Waveguide.XsectionName == null)
                continue;
            _painter.Dimension(context, dimension.From, dimension.To, dimension.Vertical, _painter.TextSecondary);
            if (dimension.Field == dragged)
                continue;
            var mid = new Point((dimension.From.X + dimension.To.X) / 2, (dimension.From.Y + dimension.To.Y) / 2);
            var text = value is { } v
                ? ProcessValueEditor.Format(dimension.Field, v) + " " + ProcessValueSpecs.Of(dimension.Field).Unit
                : StackPartTexts.T("Value.NotSpecified");
            var anchor = dimension.Vertical ? mid + new Vector(PillGapPx * 2.4, 0) : mid + new Vector(0, PillGapPx * 0.75);
            _painter.Pill(context, anchor, text, textBrush: value == null ? _painter.TextSecondary : null);
        }
    }

    private void PaintLabels(DrawingContext context, CutAwayGeometry geometry, ProcessStackScene scene)
    {
        foreach (var label in geometry.Labels)
        {
            var part = scene.Parts.FirstOrDefault(p => p.Id == label.PartId);
            if (part == null)
                continue;
            var text = StackPartTexts.For(part, scene);
            var qualifier = part.Kind switch
            {
                StackPartKind.Substrate => StackPartTexts.T("Value.NotSpecified"),
                StackPartKind.Metal => string.Empty,
                _ => part.Material ?? string.Empty,
            };
            var full = string.IsNullOrEmpty(qualifier) ? text.Title : text.Title + " · " + qualifier;
            _painter.Label(context, label, [full, text.Title], part.Kind == StackPartKind.Metal ? _painter.TextPrimary : null);
        }
    }

    /// <summary>The hover card lines of <paramref name="part"/>: what it does, its key value, material, GDS.</summary>
    public static IReadOnlyList<string> CardLines(StackPart part, StackPartText text)
    {
        var lines = new List<string> { text.What, text.Summary };
        if (part.Material != null && part.Kind != StackPartKind.UpperCladding && part.Kind != StackPartKind.LowerCladding)
            lines.Add(StackPartTexts.MaterialDisplay(part.Material));
        if (part.Gds != null)
            lines.Add(part.Gds.LayerName + " · " + StackPartTexts.Gds(part.Gds));
        return lines;
    }
}
