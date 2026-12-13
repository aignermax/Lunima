using Avalonia;
using Avalonia.Controls;

namespace CAP.Avalonia.Controls;

/// <summary>
/// Hosts a self-scrolling child (a code editor) in a star row of a scrolling page: it asks only
/// for its <see cref="Layoutable.MinHeight"/>, so a long document scrolls inside the child instead
/// of growing the page, and the child still takes all the height the row arranges it with.
/// </summary>
public sealed class FillRowDecorator : Decorator
{
    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var height = double.IsInfinity(availableSize.Height) ? MinHeight : Math.Max(MinHeight, availableSize.Height);
        Child?.Measure(new Size(availableSize.Width, height));
        return new Size(Child?.DesiredSize.Width ?? 0, MinHeight);
    }
}
