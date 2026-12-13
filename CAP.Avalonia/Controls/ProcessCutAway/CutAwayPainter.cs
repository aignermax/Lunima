using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// Drawing primitives shared by the cut-away and its top-view insets: filled and hatched polygons,
/// dimension lines, value pills, drag handles and the hover card, all in design-system colours.
/// </summary>
public sealed class CutAwayPainter
{
    private const double HatchSpacingPx = 7;
    private const double HandleRadiusPx = 6.5;
    private const double PillPaddingX = 7;
    private const double PillPaddingY = 3;
    private const double CardPadding = 10;
    private const double CardMaxWidth = 280;
    private const double CardOffset = 16;
    private const double TickPx = 4;
    private const double CaptionSize = 11;
    private const double MinLabelWidthPx = 24;
    private const double BodySize = 12;

    private readonly Typeface _typeface;
    private readonly Typeface _bold;

    /// <summary>Resolves fonts and brushes from <paramref name="host"/>'s resources.</summary>
    public CutAwayPainter(Control host)
    {
        var family = host.TryFindResource("Font.Ui", out var font) && font is FontFamily f ? f : FontFamily.Default;
        _typeface = new Typeface(family);
        _bold = new Typeface(family, weight: FontWeight.SemiBold);
        TextPrimary = Brush(host, "Brush.Text.Primary", Colors.White);
        TextSecondary = Brush(host, "Brush.Text.Secondary", Colors.LightGray);
        Surface = Brush(host, "Brush.Surface.Overlay", Colors.Black);
        Border = Brush(host, "Brush.Border.Strong", Colors.Gray);
        Accent = Brush(host, "Brush.Accent", Colors.CornflowerBlue);
        Danger = Brush(host, "Brush.Danger", Colors.IndianRed);
        Warning = Brush(host, "Brush.Warning", Colors.Orange);
    }

    /// <summary>Primary text.</summary>
    public IBrush TextPrimary { get; }
    /// <summary>Secondary text.</summary>
    public IBrush TextSecondary { get; }
    /// <summary>Card and pill background.</summary>
    public IBrush Surface { get; }
    /// <summary>Card and pill border.</summary>
    public IBrush Border { get; }
    /// <summary>Selection and handles.</summary>
    public IBrush Accent { get; }
    /// <summary>Forbidden zones.</summary>
    public IBrush Danger { get; }
    /// <summary>Limits reached.</summary>
    public IBrush Warning { get; }

    /// <summary>Builds a closed polygon geometry.</summary>
    public static StreamGeometry Polygon(IReadOnlyList<Point> points)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(points[0], true);
        for (var i = 1; i < points.Count; i++)
            ctx.LineTo(points[i]);
        ctx.EndFigure(true);
        return geometry;
    }

    /// <summary>Fills <paramref name="geometry"/> with diagonal hatch lines.</summary>
    public static void Hatch(DrawingContext context, Geometry geometry, Color color)
    {
        var bounds = geometry.Bounds;
        var pen = new Pen(new SolidColorBrush(color), 1);
        using (context.PushGeometryClip(geometry))
        {
            for (var x = bounds.Left - bounds.Height; x < bounds.Right; x += HatchSpacingPx)
                context.DrawLine(pen, new Point(x, bounds.Bottom), new Point(x + bounds.Height, bounds.Top));
        }
    }

    /// <summary>Draws a dimension line with end ticks.</summary>
    public void Dimension(DrawingContext context, Point from, Point to, bool vertical, IBrush brush)
    {
        var pen = new Pen(brush, 1);
        context.DrawLine(pen, from, to);
        var tick = vertical ? new Vector(TickPx, 0) : new Vector(0, TickPx);
        context.DrawLine(pen, from - tick, from + tick);
        context.DrawLine(pen, to - tick, to + tick);
    }

    /// <summary>Draws a value pill centred on <paramref name="center"/>; returns its rectangle.</summary>
    public Rect Pill(DrawingContext context, Point center, string text, IBrush? outline = null, IBrush? textBrush = null) =>
        DrawPill(context, center, text, outline, textBrush, leftAligned: false);

    /// <summary>Draws a value pill whose left edge is at <paramref name="leftMiddle"/>; returns its rectangle.</summary>
    public Rect PillFromLeft(DrawingContext context, Point leftMiddle, string text, IBrush? outline = null, IBrush? textBrush = null) =>
        DrawPill(context, leftMiddle, text, outline, textBrush, leftAligned: true);

    private Rect DrawPill(DrawingContext context, Point at, string text, IBrush? outline, IBrush? textBrush, bool leftAligned)
    {
        var formatted = Text(text, BodySize, textBrush ?? TextPrimary, _bold);
        var width = formatted.Width + 2 * PillPaddingX;
        var left = leftAligned ? at.X : at.X - width / 2;
        var rect = new Rect(left, at.Y - formatted.Height / 2 - PillPaddingY, width, formatted.Height + 2 * PillPaddingY);
        context.DrawRectangle(Surface, new Pen(outline ?? Border, 1), rect, rect.Height / 2, rect.Height / 2);
        context.DrawText(formatted, new Point(rect.X + PillPaddingX, rect.Y + PillPaddingY));
        return rect;
    }

    /// <summary>Draws a round drag handle with an arrow hint.</summary>
    public void Handle(DrawingContext context, Point center, bool vertical, bool active)
    {
        var radius = active ? HandleRadiusPx + 1.5 : HandleRadiusPx;
        context.DrawEllipse(Accent, new Pen(TextPrimary, 1.5), center, radius, radius);
        var arrow = new Pen(TextPrimary, 1.2);
        var a = vertical ? new Vector(0, radius - 2.5) : new Vector(radius - 2.5, 0);
        context.DrawLine(arrow, center - a, center + a);
    }

    /// <summary>The handle hit radius: a little larger than drawn, for comfortable grabbing.</summary>
    public static double HandleHitRadius => HandleRadiusPx + 5;

    /// <summary>Writes a one-line label starting at <paramref name="baselineLeft"/>, cut to <paramref name="maxWidth"/>.</summary>
    public void Label(DrawingContext context, Point baselineLeft, string text, double maxWidth, IBrush? brush = null) =>
        Label(context, new CutAwayLabel(string.Empty, baselineLeft, maxWidth), [text], brush);

    /// <summary>True when <paramref name="text"/> fits <paramref name="maxWidth"/> as a label.</summary>
    public bool Fits(string text, double maxWidth) => Text(text, CaptionSize, TextSecondary, _typeface).Width <= maxWidth;

    /// <summary>
    /// Writes the first of <paramref name="candidates"/> that fits the label's room, longest first;
    /// when none fits, the last one is cut with an ellipsis.
    /// </summary>
    public void Label(DrawingContext context, CutAwayLabel label, IReadOnlyList<string> candidates, IBrush? brush = null)
    {
        if (label.MaxWidth < MinLabelWidthPx || candidates.Count == 0)
            return;
        FormattedText? formatted = null;
        foreach (var candidate in candidates)
        {
            formatted = Text(candidate, CaptionSize, brush ?? TextSecondary, _typeface);
            if (formatted.Width <= label.MaxWidth)
                break;
        }
        formatted!.MaxTextWidth = label.MaxWidth;
        formatted.MaxLineCount = 1;
        formatted.Trimming = TextTrimming.CharacterEllipsis;
        var width = Math.Min(formatted.Width, label.MaxWidth);
        var x = label.RightAligned ? label.Anchor.X - width : label.Anchor.X;
        context.DrawText(formatted, new Point(x, label.Anchor.Y - formatted.Height));
    }

    /// <summary>Draws the hover card near <paramref name="pointer"/>, kept inside <paramref name="bounds"/>.</summary>
    public void Card(DrawingContext context, Point pointer, Rect bounds, string title, IReadOnlyList<string> lines)
    {
        var heading = Text(title, BodySize, TextPrimary, _bold);
        heading.MaxTextWidth = CardMaxWidth;
        var body = new List<FormattedText>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            var text = Text(line, CaptionSize, TextSecondary, _typeface);
            text.MaxTextWidth = CardMaxWidth;
            body.Add(text);
        }
        var width = Math.Max(heading.Width, body.Count == 0 ? 0 : body.Max(b => b.Width)) + 2 * CardPadding;
        var height = heading.Height + body.Sum(b => b.Height + 3) + 2 * CardPadding;
        var x = pointer.X + CardOffset + width > bounds.Right ? pointer.X - CardOffset - width : pointer.X + CardOffset;
        var y = Math.Clamp(pointer.Y + CardOffset, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - height));
        var rect = new Rect(Math.Max(bounds.Left, x), y, width, height);
        context.DrawRectangle(Surface, new Pen(Border, 1), rect, 6, 6);
        var cursor = new Point(rect.X + CardPadding, rect.Y + CardPadding);
        context.DrawText(heading, cursor);
        cursor = cursor.WithY(cursor.Y + heading.Height + 3);
        foreach (var text in body)
        {
            context.DrawText(text, cursor);
            cursor = cursor.WithY(cursor.Y + text.Height + 3);
        }
    }

    private FormattedText Text(string text, double size, IBrush brush, Typeface typeface) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);

    private static IBrush Brush(Control host, string key, Color fallback) =>
        host.TryFindResource(key, out var value) && value is IBrush brush ? brush : new SolidColorBrush(fallback);
}
