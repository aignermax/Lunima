using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// Lays out the cut-away wafer as a cabinet projection: the cut face is a true cross-section
/// (handles there move straight up or sideways), the depth recedes up and to the right. From the
/// bottom: wafer, bottom cladding, companion bands on its surface, the waveguide core, and the top
/// cladding as see-through glass over the back part only, so the core lies open at the front.
/// Metal lines sit on the glass. Sizes use <see cref="SchematicScale"/>, fitted to the control.
/// </summary>
public static class CutAwayLayout
{
    private const double MarginLeft = 16;
    private const double MarginRight = 16;
    private const double MarginTop = 14;
    private const double MarginBottom = 14;
    private const double SubstratePx = 46;
    private const double LowerCladdingPx = 38;
    private const double CladdingAboveCorePx = 30;
    private const double MetalPx = 9;
    private const double CutDepth = 0.42;
    private const double MetalDepthStart = 0.52;
    private const double MetalDepthEnd = 0.95;
    private const double DepthXPerPx = 0.78;
    private const double DepthYPerPx = 0.45;
    private const double DepthOfSize = 0.5;
    private const double MinDepthPx = 90;
    private const double MaxDepthPx = 230;
    private const double MinScale = 0.45;
    private const double MaxScale = 1.8;
    private const double LeftRoomPx = 50;
    private const double RightRoomPx = 40;
    private const double PillRoomPx = 110;
    private const double LayerLabelRoomPx = 150;
    private const double WidthPillHalfPx = 45;
    private const double MetalGapPx = 22;
    private const double UndeclaredBandPx = 24;
    private const double MinBandPx = 4;
    private const double DimensionOffsetPx = 14;
    private const double LabelInsetPx = 10;
    private const double LabelHalfHeightPx = 8;
    private const double SpareShiftFraction = 0.35;
    private const double MetalLabelLiftPx = 18;
    private const double MetalLabelRoomPx = 24;

    /// <summary>Lays out <paramref name="scene"/> in <paramref name="size"/>.</summary>
    /// <param name="scene">What to draw.</param>
    /// <param name="size">Control size.</param>
    /// <param name="build">Build-up animation progress, 0 to 1.</param>
    /// <param name="frozenScale">Scale to keep, so a dragged handle stays under the pointer; null to fit.</param>
    public static CutAwayGeometry Compute(ProcessStackScene scene, Size size, double build, double? frozenScale = null)
    {
        var depth = Math.Clamp(Math.Min(size.Width, size.Height) * DepthOfSize, MinDepthPx, MaxDepthPx);
        var frame = new Frame(size, depth * DepthXPerPx, -depth * DepthYPerPx);
        var core = new CoreSize(
            scene.CoreThicknessNm is { } t ? SchematicScale.ThicknessPx(t) : SchematicScale.UndeclaredThicknessPx,
            scene.Waveguide.WidthUm is { } w ? SchematicScale.WidthPx(w) : SchematicScale.UndeclaredWidthPx);
        var bands = scene.Bands.Select(b => (Band: b, Reach: BandReach(b, core.Width))).OrderByDescending(b => b.Reach).ToList();
        var metals = scene.Metals.Select(m => (Metal: m, Width: SchematicScale.WidthPx(m.WidthUm))).ToList();

        var bandReach = bands.Count == 0 ? 0 : bands[0].Reach;
        var heaterHalf = metals.Where(m => m.Metal.IsHeater).Select(m => m.Width / 2).DefaultIfEmpty(0).Max();
        var neededLeft = core.Width / 2 + bandReach + LeftRoomPx;
        var neededRight = Math.Max(core.Width / 2 + bandReach + PillRoomPx + LayerLabelRoomPx,
            Math.Max(core.Width / 2 + bandReach, heaterHalf) + metals.Where(m => !m.Metal.IsHeater).Sum(m => m.Width + MetalGapPx) + RightRoomPx);
        var stack = SubstratePx + LowerCladdingPx + core.Thickness + CladdingAboveCorePx + MetalPx;
        var scale = frozenScale ?? Math.Clamp(
            Math.Min((frame.Bottom - MarginTop - (metals.Count > 0 ? MetalLabelRoomPx : 0) + frame.DepthY) / stack,
                frame.FaceWidth / (neededLeft + neededRight)),
            MinScale, MaxScale);
        var spare = Math.Max(0, frame.FaceWidth - (neededLeft + neededRight) * scale);
        var xc = frame.Left + neededLeft * scale + spare * SpareShiftFraction;

        var builder = new FaceBuilder(frame, build);
        var z = new Heights(SubstratePx * scale, LowerCladdingPx * scale, core.Thickness * scale,
            CladdingAboveCorePx * scale, MetalPx * scale);
        var half = core.Width * scale / 2;
        builder.Box(StackPartIds.Substrate, CutAwayPaint.Substrate, true, frame.Left, frame.Right, 0, z.SubstrateTop, 0, 1, Reveal.Substrate);
        builder.Box(StackPartIds.LowerCladding, CutAwayPaint.Cladding, true, frame.Left, frame.Right, z.SubstrateTop, z.CladTop, 0, 1, Reveal.LowerCladding);
        foreach (var (band, reach) in bands)
        {
            var paint = band.Role switch
            {
                WaveguideCompanionRole.KeepOut => CutAwayPaint.KeepOut,
                WaveguideCompanionRole.Cladding => CutAwayPaint.CladdingBand,
                _ => CutAwayPaint.Trench,
            };
            builder.Flat(band.Id, paint, xc - half - reach * scale, xc - half, z.CladTop, Reveal.Bands);
            builder.Flat(band.Id, paint, xc + half, xc + half + reach * scale, z.CladTop, Reveal.Bands);
        }
        var coreSchematic = scene.CoreThicknessNm == null || scene.Waveguide.WidthUm == null;
        builder.Box(StackPartIds.Waveguide, CutAwayPaint.Core, coreSchematic, xc - half, xc + half, z.CladTop, z.CoreTop, 0, 1, Reveal.Core);
        builder.Box(StackPartIds.UpperCladding, CutAwayPaint.Glass, true, frame.Left, frame.Right, z.CladTop, z.GlassTop, CutDepth, 1, Reveal.UpperCladding);
        AddMetals(builder, metals, xc, half + bandReach * scale, scale, frame.Right, z);

        var handles = new List<CutAwayHandle>
        {
            new(ProcessValueField.CoreThicknessNm, frame.P(xc, z.CoreTop, 0), true),
        };
        if (scene.Waveguide.XsectionName != null)
            handles.Add(new(ProcessValueField.WidthUm, frame.P(xc + half, (z.CladTop + z.CoreTop) / 2, 0), false));
        var dimensions = new List<CutAwayDimension>
        {
            new(ProcessValueField.CoreThicknessNm, frame.P(xc + half + DimensionOffsetPx, z.CladTop, 0),
                frame.P(xc + half + DimensionOffsetPx, z.CoreTop, 0), true),
            new(ProcessValueField.WidthUm, frame.P(xc - half, z.CladTop - DimensionOffsetPx, 0),
                frame.P(xc + half, z.CladTop - DimensionOffsetPx, 0), false),
        };
        var labels = LayerLabels(frame, z, xc, half + bandReach * scale, half);
        var minWidthGhost = scene.Waveguide.MinWidthUm is { } minWidth && minWidth < (scene.Waveguide.WidthUm ?? 0)
            ? new Rect(frame.P(xc - SchematicScale.WidthPx(minWidth) * scale / 2, z.CoreTop, 0),
                frame.P(xc + SchematicScale.WidthPx(minWidth) * scale / 2, z.CladTop, 0))
            : (Rect?)null;

        labels.AddRange(builder.Labels);
        return new CutAwayGeometry(builder.Faces, handles, dimensions, labels,
            new Rect(frame.P(xc - half, z.CoreTop, 0), frame.P(xc + half, z.CladTop, 0)),
            (frame.P(xc, z.CoreTop, 0), frame.P(xc, z.CoreTop, 1)), minWidthGhost, scale, Ramp(build, Reveal.Glow));
    }

    private static void AddMetals(FaceBuilder builder, List<(MetalSpec Metal, double Width)> metals, double xc,
        double clearHalf, double scale, double right, Heights z)
    {
        var heaterHalf = metals.Where(m => m.Metal.IsHeater).Select(m => m.Width * scale / 2).DefaultIfEmpty(0).Max();
        var routing = metals.Where(m => !m.Metal.IsHeater).ToList();
        var start = xc + Math.Max(clearHalf, heaterHalf) + MetalGapPx * scale;
        var needed = routing.Sum(m => (m.Width + MetalGapPx) * scale);
        var squeeze = needed <= 0 ? 1 : Math.Min(1, (right - start) / needed);
        foreach (var (metal, width) in metals.Where(m => m.Metal.IsHeater))
        {
            builder.Box(metal.Id, CutAwayPaint.Heater, false, xc - width * scale / 2, xc + width * scale / 2,
                z.GlassTop, z.MetalTop, MetalDepthStart, MetalDepthEnd, Reveal.Metals);
            builder.Label(metal.Id, xc - width * scale / 2, z.MetalTop + MetalLabelLiftPx, MetalDepthEnd, (width + MetalGapPx) * scale);
        }
        foreach (var (metal, width) in routing)
        {
            var w = width * scale * squeeze;
            builder.Box(metal.Id, CutAwayPaint.Metal, false, start, start + w, z.GlassTop, z.MetalTop,
                MetalDepthStart, MetalDepthEnd, Reveal.Metals);
            builder.Label(metal.Id, start, z.MetalTop + MetalLabelLiftPx, MetalDepthEnd, w + MetalGapPx * scale * squeeze);
            start += w + MetalGapPx * scale * squeeze;
        }
    }

    private static List<CutAwayLabel> LayerLabels(Frame frame, Heights z, double xc, double clearHalf, double coreHalf)
    {
        var right = frame.Right - LabelInsetPx;
        return new List<CutAwayLabel>
        {
            new(StackPartIds.Substrate, frame.P(right, z.SubstrateTop / 2 + LabelHalfHeightPx, 0), frame.FaceWidth * 0.6, true),
            new(StackPartIds.LowerCladding, frame.P(right, (z.SubstrateTop + z.CladTop) / 2 + LabelHalfHeightPx, 0),
                right - xc - Math.Max(clearHalf, WidthPillHalfPx) - LabelInsetPx, true),
            new(StackPartIds.UpperCladding, frame.P(right, (z.CladTop + z.GlassTop) / 2 + LabelHalfHeightPx, CutDepth),
                right - xc - coreHalf - PillRoomPx, true),
        };
    }

    private static double BandReach(BandSpec band, double coreWidthPx) =>
        band.OffsetUm is { } offset ? Math.Max(MinBandPx, SchematicScale.WidthPx(offset))
        : band.WidthUm is { } width ? Math.Max(MinBandPx, (SchematicScale.WidthPx(width) - coreWidthPx) / 2)
        : UndeclaredBandPx;

    private static double Ramp(double build, (double Start, double End) cue) =>
        Math.Clamp((build - cue.Start) / (cue.End - cue.Start), 0, 1);

    private readonly record struct CoreSize(double Thickness, double Width);

    private readonly record struct Heights(double Substrate, double Cladding, double Core, double AboveCore, double Metal)
    {
        public double SubstrateTop => Substrate;
        public double CladTop => Substrate + Cladding;
        public double CoreTop => CladTop + Core;
        public double GlassTop => CoreTop + AboveCore;
        public double MetalTop => GlassTop + Metal;
    }

    private static class Reveal
    {
        public static readonly (double, double) Substrate = (0.00, 0.25);
        public static readonly (double, double) LowerCladding = (0.12, 0.40);
        public static readonly (double, double) Bands = (0.30, 0.55);
        public static readonly (double, double) Core = (0.30, 0.60);
        public static readonly (double, double) UpperCladding = (0.50, 0.78);
        public static readonly (double, double) Metals = (0.65, 0.92);
        public static readonly (double, double) Glow = (0.85, 1.00);
    }

    /// <summary>The projection: x to the right, z up from the bottom margin, depth d from 0 (cut face) to 1.</summary>
    private sealed class Frame
    {
        public Frame(Size size, double depthX, double depthY)
        {
            DepthX = depthX;
            DepthY = depthY;
            Left = MarginLeft;
            FaceWidth = Math.Max(1, size.Width - MarginLeft - MarginRight - depthX);
            Bottom = size.Height - MarginBottom;
        }

        public double DepthX { get; }
        public double DepthY { get; }
        public double Left { get; }
        public double FaceWidth { get; }
        public double Right => Left + FaceWidth;
        public double Bottom { get; }

        public Point P(double x, double z, double d) => new(x + d * DepthX, Bottom - z + d * DepthY);
    }

    private sealed class FaceBuilder
    {
        private readonly Frame _frame;
        private readonly double _build;

        public FaceBuilder(Frame frame, double build)
        {
            _frame = frame;
            _build = build;
        }

        public List<CutAwayFace> Faces { get; } = new();

        public List<CutAwayLabel> Labels { get; } = new();

        public void Label(string id, double x, double z, double d, double maxWidth) =>
            Labels.Add(new CutAwayLabel(id, _frame.P(x, z, d), maxWidth));

        public void Box(string id, CutAwayPaint paint, bool hatched, double x0, double x1, double z0, double z1,
            double d0, double d1, (double, double) cue)
        {
            var reveal = Ramp(_build, cue);
            var p = _frame;
            Faces.Add(new(id, CutAwayFaceKind.Side, new[] { p.P(x1, z0, d0), p.P(x1, z0, d1), p.P(x1, z1, d1), p.P(x1, z1, d0) }, paint, hatched, reveal));
            Faces.Add(new(id, CutAwayFaceKind.Top, new[] { p.P(x0, z1, d0), p.P(x1, z1, d0), p.P(x1, z1, d1), p.P(x0, z1, d1) }, paint, hatched, reveal));
            Faces.Add(new(id, CutAwayFaceKind.Front, new[] { p.P(x0, z0, d0), p.P(x1, z0, d0), p.P(x1, z1, d0), p.P(x0, z1, d0) }, paint, hatched, reveal));
        }

        public void Flat(string id, CutAwayPaint paint, double x0, double x1, double z, (double, double) cue)
        {
            var p = _frame;
            Faces.Add(new(id, CutAwayFaceKind.Top, new[] { p.P(x0, z, 0), p.P(x1, z, 0), p.P(x1, z, 1), p.P(x0, z, 1) },
                paint, paint == CutAwayPaint.Trench, Ramp(_build, cue)));
        }
    }
}
