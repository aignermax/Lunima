using System.Collections.Generic;
using Avalonia;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>Which face of a block a polygon is; decides its shading.</summary>
public enum CutAwayFaceKind
{
    /// <summary>The cut face, looking straight at the cross-section.</summary>
    Front,
    /// <summary>The upper surface.</summary>
    Top,
    /// <summary>The right-hand side.</summary>
    Side,
}

/// <summary>What a face is filled with.</summary>
public enum CutAwayPaint
{
    /// <summary>The wafer.</summary>
    Substrate,
    /// <summary>Opaque cladding below the core.</summary>
    Cladding,
    /// <summary>See-through cladding above the core.</summary>
    Glass,
    /// <summary>The light-guiding core.</summary>
    Core,
    /// <summary>A trench band.</summary>
    Trench,
    /// <summary>A cladding band.</summary>
    CladdingBand,
    /// <summary>A keep-out band.</summary>
    KeepOut,
    /// <summary>A heater line.</summary>
    Heater,
    /// <summary>A routing metal line.</summary>
    Metal,
}

/// <summary>One drawn polygon, in drawing order.</summary>
/// <param name="PartId">Part it belongs to, for hover and selection.</param>
/// <param name="Kind">Which face of the block.</param>
/// <param name="Points">Corners in control coordinates.</param>
/// <param name="Paint">Fill.</param>
/// <param name="Hatched">True when the part is drawn schematically.</param>
/// <param name="Reveal">Build-up animation progress of the part, 0 hidden to 1 in place.</param>
public sealed record CutAwayFace(
    string PartId, CutAwayFaceKind Kind, IReadOnlyList<Point> Points, CutAwayPaint Paint, bool Hatched, double Reveal);

/// <summary>A drag handle on the cut face.</summary>
/// <param name="Field">The value it changes.</param>
/// <param name="Center">Position in control coordinates.</param>
/// <param name="Vertical">True for an up/down handle.</param>
public sealed record CutAwayHandle(ProcessValueField Field, Point Center, bool Vertical);

/// <summary>A dimension line with its value label.</summary>
/// <param name="Field">The value shown.</param>
/// <param name="From">Line start.</param>
/// <param name="To">Line end.</param>
/// <param name="Vertical">True for a vertical dimension.</param>
public sealed record CutAwayDimension(ProcessValueField Field, Point From, Point To, bool Vertical);

/// <summary>Where a part's name is written on the drawing.</summary>
/// <param name="PartId">The part.</param>
/// <param name="Anchor">Baseline corner of the text: its left end, or its right end when <paramref name="RightAligned"/>.</param>
/// <param name="MaxWidth">Room for the text.</param>
/// <param name="RightAligned">True when the text ends at the anchor.</param>
public sealed record CutAwayLabel(string PartId, Point Anchor, double MaxWidth, bool RightAligned = false);

/// <summary>The laid-out cut-away: everything the canvas draws and hit-tests.</summary>
/// <param name="Faces">Polygons, back to front.</param>
/// <param name="Handles">Drag handles.</param>
/// <param name="Dimensions">Dimension lines.</param>
/// <param name="Labels">Part names.</param>
/// <param name="CoreFront">The core's cut face, where the light glows.</param>
/// <param name="CoreTopCenterline">Front and back point of the core's top centre line, for the travelling light.</param>
/// <param name="MinWidthGhost">The cut face at the fab minimum width, or null.</param>
/// <param name="Scale">Pixels per schematic pixel; frozen during a drag.</param>
/// <param name="GlowReveal">Build-up progress of the light.</param>
public sealed record CutAwayGeometry(
    IReadOnlyList<CutAwayFace> Faces, IReadOnlyList<CutAwayHandle> Handles, IReadOnlyList<CutAwayDimension> Dimensions,
    IReadOnlyList<CutAwayLabel> Labels, Rect CoreFront, (Point Front, Point Back) CoreTopCenterline, Rect? MinWidthGhost,
    double Scale, double GlowReveal)
{
    /// <summary>Returns the part under <paramref name="point"/>, front-most first, or null.</summary>
    public string? HitTest(Point point)
    {
        for (var i = Faces.Count - 1; i >= 0; i--)
            if (Faces[i].Reveal > 0.5 && Contains(Faces[i].Points, point))
                return Faces[i].PartId;
        return null;
    }

    /// <summary>Returns the handle within <paramref name="radius"/> of <paramref name="point"/>, or null.</summary>
    public CutAwayHandle? HandleAt(Point point, double radius)
    {
        foreach (var handle in Handles)
        {
            var delta = handle.Center - point;
            if (delta.X * delta.X + delta.Y * delta.Y <= radius * radius)
                return handle;
        }
        return null;
    }

    private static bool Contains(IReadOnlyList<Point> polygon, Point p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
}
