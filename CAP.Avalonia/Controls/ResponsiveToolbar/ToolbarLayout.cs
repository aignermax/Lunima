namespace CAP.Avalonia.Controls.ResponsiveToolbar;

/// <summary>Measured group geometry; larger priorities stay inline longer.</summary>
public sealed record ToolbarGroupMeasure(double Width, int Priority, int ItemCount);

/// <summary>Pure priority+ selection with an explicit previous state and recovery margin.</summary>
public static class ToolbarLayout
{
    /// <summary>Selects overflow groups; a solitary command stays inline, displacing another group if necessary.</summary>
    public static IReadOnlySet<int> Calculate(double availableWidth,
        IReadOnlyList<ToolbarGroupMeasure> groups, double overflowWidth,
        IReadOnlySet<int>? previous = null, double recoveryMargin = 0)
    {
        var overflow = SelectOverflow(availableWidth, groups, overflowWidth);
        if (previous is not { Count: > 0 } || recoveryMargin <= 0 || previous.All(overflow.Contains)
            || overflow.Any(i => !previous.Contains(i)))
            return overflow;

        var recovered = SelectOverflow(availableWidth - recoveryMargin, groups, overflowWidth);
        if (recovered.All(previous.Contains)) return recovered;

        var previousWidth = groups.Where((_, i) => !previous.Contains(i)).Sum(g => g.Width) + overflowWidth;
        return previousWidth <= availableWidth ? new HashSet<int>(previous) : overflow;
    }

    private static IReadOnlySet<int> SelectOverflow(double availableWidth,
        IReadOnlyList<ToolbarGroupMeasure> groups, double overflowWidth)
    {
        var overflow = new HashSet<int>();
        var width = groups.Sum(g => g.Width);
        var budget = Math.Max(0, availableWidth);
        if (width <= budget) return overflow;

        foreach (var index in Enumerable.Range(0, groups.Count)
                     .Where(i => groups[i].ItemCount > 0)
                     .OrderBy(i => groups[i].Priority).ThenByDescending(i => i))
        {
            overflow.Add(index);
            width -= groups[index].Width;
            if (width + overflowWidth <= budget)
                break;
        }

        if (overflow.Sum(i => groups[i].ItemCount) != 1) return overflow;
        var solitary = overflow.Single();
        overflow.Clear();
        width = groups.Sum(g => g.Width);
        foreach (var index in Enumerable.Range(0, groups.Count)
                     .Where(i => i != solitary && groups[i].ItemCount > 0)
                     .OrderBy(i => groups[i].Priority).ThenByDescending(i => i))
        {
            overflow.Add(index);
            width -= groups[index].Width;
            if (width + overflowWidth <= budget && overflow.Sum(i => groups[i].ItemCount) > 1) break;
        }
        if (overflow.Count > 0 && (width + overflowWidth > budget || overflow.Sum(i => groups[i].ItemCount) == 1))
            overflow.Add(solitary);
        return overflow;
    }
}
