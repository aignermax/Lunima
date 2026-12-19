using System.Globalization;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Routing;

namespace CAP.Avalonia.ViewModels.Canvas.Services;

/// <summary>
/// Chooses the routing grid rectangle while an ordinary group (not a die) is edited. The grid
/// must hold every pin it routes from, so it covers the chip and the group's content. A grid
/// cell costs several bytes, so the rectangle is kept within <see cref="MaxGridCells"/>: a
/// group far away from the chip gets a grid around its content only, and content that is
/// itself too large is clamped around its centre with a warning instead of being allocated.
/// </summary>
public sealed class GroupRoutingBounds
{
    /// <summary>
    /// Free space the grid keeps around the group's content, so its wires can still detour
    /// around their components.
    /// </summary>
    public const double ContentMarginMicrometers = 500.0;

    /// <summary>
    /// Largest grid, in cells, a group edit may allocate (about 0.7 GB with the per-cell
    /// routing caches); far above any real chip at the default cell size.
    /// </summary>
    public const double MaxGridCells = 40_000_000;

    private readonly Action<string>? _warn;

    /// <summary>Creates the calculator; <paramref name="warn"/> receives clamping warnings.</summary>
    public GroupRoutingBounds(Action<string>? warn = null) => _warn = warn;

    /// <summary>
    /// The grid rectangle for <paramref name="components"/> inside <paramref name="scope"/>:
    /// their union when it fits <see cref="MaxGridCells"/>, else the content alone, else the
    /// content clamped to the budget around its centre. An optional origin preserves the
    /// physical cell lattice when the content bounds change.
    /// </summary>
    public DieOutline Compute(DieOutline scope, IReadOnlyCollection<Component> components, double cellSizeMicrometers,
        RoutingGridOrigin? origin = null)
    {
        if (components.Count == 0)
            return scope;
        var content = AlignOrigin(ContentOutline(components), cellSizeMicrometers, origin);
        var union = AlignOrigin(Union(scope, content), cellSizeMicrometers, origin);
        if (Cells(union, cellSizeMicrometers) <= MaxGridCells)
            return union;
        if (Cells(content, cellSizeMicrometers) <= MaxGridCells)
            return content;
        var clamped = Clamp(content, cellSizeMicrometers, origin);
        _warn?.Invoke(string.Format(CultureInfo.InvariantCulture,
            "Group content spans {0:F0} x {1:F0} µm, too large for one routing grid; routing is limited to {2:F0} x {3:F0} µm around its centre.",
            content.Width, content.Height, clamped.Width, clamped.Height));
        return clamped;
    }

    private static DieOutline ContentOutline(IReadOnlyCollection<Component> components)
    {
        double minX = components.Min(c => c.PhysicalX) - ContentMarginMicrometers;
        double minY = components.Min(c => c.PhysicalY) - ContentMarginMicrometers;
        double maxX = components.Max(c => c.PhysicalX + c.WidthMicrometers) + ContentMarginMicrometers;
        double maxY = components.Max(c => c.PhysicalY + c.HeightMicrometers) + ContentMarginMicrometers;
        return new DieOutline(minX, minY, maxX - minX, maxY - minY);
    }

    private static DieOutline Union(DieOutline a, DieOutline b)
    {
        double minX = Math.Min(a.X, b.X);
        double minY = Math.Min(a.Y, b.Y);
        return new DieOutline(minX, minY, Math.Max(a.Right, b.Right) - minX, Math.Max(a.Bottom, b.Bottom) - minY);
    }

    private static DieOutline AlignOrigin(DieOutline bounds, double cellSize, RoutingGridOrigin? origin)
    {
        // Content edits may shrink the grid on re-entry. Keep its sampling lattice fixed
        // so unchanged routes do not acquire component collisions after save/reload.
        if (origin == null) return bounds;
        double x = origin.X + Math.Floor((bounds.X - origin.X) / cellSize) * cellSize;
        double y = origin.Y + Math.Floor((bounds.Y - origin.Y) / cellSize) * cellSize;
        return new DieOutline(x, y, bounds.Right - x, bounds.Bottom - y);
    }

    private static double Cells(DieOutline outline, double cellSize) =>
        Math.Ceiling(outline.Width / cellSize) * Math.Ceiling(outline.Height / cellSize);

    private static DieOutline Clamp(DieOutline content, double cellSize, RoutingGridOrigin? origin)
    {
        double maxArea = MaxGridCells * cellSize * cellSize;
        double side = Math.Sqrt(maxArea);
        double width = Math.Min(content.Width, side);
        double height = Math.Min(content.Height, side);
        // Thin content keeps its full short side and is cut only along its length.
        if (content.Height < side) width = Math.Min(content.Width, maxArea / content.Height);
        if (content.Width < side) height = Math.Min(content.Height, maxArea / content.Width);
        width = Math.Floor(width / cellSize) * cellSize;
        height = Math.Floor(height / cellSize) * cellSize;
        double x = content.CenterX - width / 2;
        double y = content.CenterY - height / 2;
        if (origin != null)
        {
            x = origin.X + Math.Round((x - origin.X) / cellSize) * cellSize;
            y = origin.Y + Math.Round((y - origin.Y) / cellSize) * cellSize;
        }
        return new DieOutline(x, y, width, height);
    }
}
