using CAP_Core.Export.LayoutPlan;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Writes the cell hierarchy of a die assembly the way the Nazca export does: per die a content
/// cell (<see cref="LayoutDiePlan.ContentCellName"/>, design coordinates) placed inside a die cell
/// (<see cref="LayoutDiePlan.CellName"/>) whose origin is the die's lower-left corner and which
/// carries the die outline; the top cell places every die where it sits on the carrier.
/// </summary>
internal static class NativeGdsDieCells
{
    /// <summary>
    /// Adds the content and die cells of every planned die to <paramref name="library"/> and places
    /// the dies in <paramref name="top"/>. <paramref name="fill"/> draws a die's components and routes
    /// into its content cell.
    /// </summary>
    public static void Add(
        GdsLayoutLibrary library, GdsLayoutCell top, GdsCellNamer namer, NativeGdsCapturedDesign design,
        LayoutExportPlan layout, Action<GdsLayoutCell, int> fill)
    {
        foreach (var die in layout.Dies)
        {
            var content = new GdsLayoutCell(namer.Unique(die.ContentCellName));
            fill(content, die.Index);
            library.Cells.Add(content);

            var outline = die.Outline;
            var cell = new GdsLayoutCell(namer.Unique(die.CellName));
            cell.Elements.Add(new GdsReferenceElement(content.Name, new GdsLayoutPoint(-outline.X, outline.Y + outline.Height)));
            cell.Elements.Add(new GdsBoundaryElement(NativeGdsLayers.DieFrame, new[]
            {
                new GdsLayoutPoint(0, 0), new GdsLayoutPoint(outline.Width, 0),
                new GdsLayoutPoint(outline.Width, outline.Height), new GdsLayoutPoint(0, outline.Height),
            }));
            library.Cells.Add(cell);
            top.Elements.Add(new GdsReferenceElement(cell.Name, new GdsLayoutPoint(outline.X, -(outline.Y + outline.Height))));
        }
    }
}
