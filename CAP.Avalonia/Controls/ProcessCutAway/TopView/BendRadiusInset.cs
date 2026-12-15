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
/// Top view of the tightest bend, true to scale: the waveguide turns a quarter circle at the
/// recommended radius, and the red quarter disc inside the minimum radius is where a bend would
/// leak light. One handle drags the minimum radius, one the recommended radius; the minimum can
/// never pass the recommended one. Both values are written in a small legend beside the drawing,
/// so the labels never collide with the arcs however close the two radii are.
/// </summary>
public sealed class BendRadiusInset : TopViewInsetBase
{
    private const double Pad = 12;
    private const double LeadInPx = 34;
    private const double LeadOutPx = 22;
    private const double LabelRoomPx = 150;
    private const double FillFraction = 0.8;
    private const double UndeclaredRadiusUm = 20;
    private const double MinHandleAngle = 58 * Math.PI / 180;
    private const double RecommendedHandleAngle = 24 * Math.PI / 180;
    private const double MinStrokePx = 3;
    private const int ArcSegments = 32;
    private const double ZoneLabelWidthFraction = 0.62;
    private const double ZoneLabelDepthFraction = 0.42;
    private const double ZoneLabelIndentPx = 4;
    private const double LegendIndentPx = 8;
    private const double LegendFirstRowPx = 14;
    private const double LegendRowPx = 22;
    private const double LegendSamplePx = 16;
    private const double LegendSampleLiftPx = 4;
    private const double LegendGapPx = 6;

    private Point _center;

    /// <summary>Centre of the drawn bend; exposed for tests that drag a radius.</summary>
    public Point Center => _center;

    /// <inheritdoc/>
    protected override string PartId => StackPartIds.Waveguide;

    /// <inheritdoc/>
    protected override (double, IReadOnlyList<InsetHandle>) Arrange(ProcessCutAwayViewModel editor, Size size, double? frozenScale)
    {
        _center = new Point(Pad + LeadInPx, Pad + LeadOutPx);
        var room = Math.Max(10, Math.Min(size.Width - _center.X - LabelRoomPx, size.Height - _center.Y - Pad));
        var largest = Math.Max(Math.Max(editor.ValueOf(ProcessValueField.MinRadiusUm) ?? 0,
            editor.ValueOf(ProcessValueField.RecommendedRadiusUm) ?? 0), 0);
        var scale = frozenScale ?? room * FillFraction / (largest > 0 ? largest : UndeclaredRadiusUm);
        if (editor.SelectedXsection == null)
            return (scale, Array.Empty<InsetHandle>());
        var handles = new List<InsetHandle>
        {
            new(ProcessValueField.MinRadiusUm, OnArc(MinRadiusPx(editor, scale), MinHandleAngle), false),
            new(ProcessValueField.RecommendedRadiusUm, OnArc(RecommendedRadiusPx(editor, scale), RecommendedHandleAngle), false),
        };
        return (scale, handles);
    }

    /// <inheritdoc/>
    protected override void Paint(DrawingContext context, CutAwayPainter painter, ProcessCutAwayViewModel editor, InsetHandle? active, bool dragging)
    {
        var minPx = MinRadiusPx(editor, Scale);
        var recPx = RecommendedRadiusPx(editor, Scale);
        var zone = Pie(minPx);
        context.DrawGeometry(new SolidColorBrush(CutAwayPalette.ForbiddenFill), null, zone);
        CutAwayPainter.Hatch(context, zone, CutAwayPalette.ForbiddenHatch);
        context.DrawGeometry(null, new Pen(painter.Danger, 1.2, new DashStyle(new double[] { 4, 3 }, 0)), Arc(minPx));
        var stroke = Math.Max(MinStrokePx, (editor.ValueOf(ProcessValueField.WidthUm) ?? 0) * Scale);
        var core = new SolidColorBrush(CutAwayPalette.Fill(CutAwayPaint.Core, CutAwayFaceKind.Top, editor.Scene.CoreMaterial, null));
        var pen = new Pen(core, stroke, lineCap: PenLineCap.Flat);
        context.DrawLine(pen, new Point(_center.X - LeadInPx, _center.Y + recPx), new Point(_center.X, _center.Y + recPx));
        context.DrawGeometry(null, pen, Arc(recPx));
        context.DrawLine(pen, new Point(_center.X + recPx, _center.Y), new Point(_center.X + recPx, _center.Y - LeadOutPx));

        var tooTight = StackPartTexts.T("TopView.TooTight");
        if (painter.Fits(tooTight, minPx * ZoneLabelWidthFraction))
            painter.Label(context, new Point(_center.X + ZoneLabelIndentPx, _center.Y + minPx * ZoneLabelDepthFraction), tooTight,
                minPx * ZoneLabelWidthFraction, painter.Danger);
        if (editor.SelectedXsection == null)
        {
            painter.Label(context, new Point(Pad, Bounds.Height - Pad), StackPartTexts.T("TopView.NoWaveguide"), Bounds.Width - 2 * Pad);
            return;
        }
        var legendX = Bounds.Width - LabelRoomPx + LegendIndentPx;
        LegendLine(context, painter, ProcessValueField.RecommendedRadiusUm, new Point(legendX, _center.Y + LegendFirstRowPx),
            "TopView.Recommended", new Pen(core, MinStrokePx), editor, active, dragging);
        LegendLine(context, painter, ProcessValueField.MinRadiusUm, new Point(legendX, _center.Y + LegendFirstRowPx + LegendRowPx),
            "TopView.Minimum", new Pen(painter.Danger, 1.2, new DashStyle(new double[] { 4, 3 }, 0)), editor, active, dragging);
    }

    /// <inheritdoc/>
    protected override double ValueAt(InsetHandle handle, Point point)
    {
        var delta = point - _center;
        return Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y) / Math.Max(Scale, double.Epsilon);
    }

    private void LegendLine(DrawingContext context, CutAwayPainter painter, ProcessValueField field, Point at, string key,
        IPen sample, ProcessCutAwayViewModel editor, InsetHandle? active, bool dragging)
    {
        var text = StackPartTexts.T(key) + " " + ProcessValueEditor.Format(field, editor.ValueOf(field)) + " µm";
        context.DrawLine(sample, new Point(at.X, at.Y - LegendSampleLiftPx), new Point(at.X + LegendSamplePx, at.Y - LegendSampleLiftPx));
        var textAt = new Point(at.X + LegendSamplePx + LegendGapPx, at.Y);
        var brush = active?.Field == field ? (dragging ? painter.Accent : painter.TextPrimary) : null;
        painter.Label(context, textAt, text, Math.Max(0, Bounds.Width - textAt.X - LegendGapPx), brush);
    }

    private static double MinRadiusPx(ProcessCutAwayViewModel editor, double scale) =>
        (editor.ValueOf(ProcessValueField.MinRadiusUm) ?? 0) * scale;

    private static double RecommendedRadiusPx(ProcessCutAwayViewModel editor, double scale)
    {
        var recommended = editor.ValueOf(ProcessValueField.RecommendedRadiusUm) ?? 0;
        var minimum = editor.ValueOf(ProcessValueField.MinRadiusUm) ?? 0;
        var radius = recommended > 0 ? recommended : minimum > 0 ? minimum : UndeclaredRadiusUm;
        return radius * scale;
    }

    private Point OnArc(double radius, double angle) =>
        new(_center.X + radius * Math.Cos(angle), _center.Y + radius * Math.Sin(angle));

    private StreamGeometry Arc(double radius)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(OnArc(radius, Math.PI / 2), false);
        for (var i = ArcSegments - 1; i >= 0; i--)
            ctx.LineTo(OnArc(radius, Math.PI / 2 * i / ArcSegments));
        ctx.EndFigure(false);
        return geometry;
    }

    private StreamGeometry Pie(double radius)
    {
        var points = new List<Point> { _center };
        for (var i = 0; i <= ArcSegments; i++)
            points.Add(OnArc(radius, Math.PI / 2 * i / ArcSegments));
        return CutAwayPainter.Polygon(points);
    }
}
