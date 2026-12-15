using Avalonia;
using Avalonia.Controls;

namespace CAP.Avalonia.Controls.ResponsiveToolbar;

/// <summary>A semantic toolbar group whose original controls can be hosted in the overflow.</summary>
public sealed class ToolbarGroup : ContentControl
{
    static ToolbarGroup() => AffectsMeasure<ToolbarGroup>(PriorityProperty);

    /// <summary>Identifies the collapse priority.</summary>
    public static readonly StyledProperty<int> PriorityProperty =
        AvaloniaProperty.Register<ToolbarGroup, int>(nameof(Priority));

    /// <summary>Larger priorities remain inline longer.</summary>
    public int Priority { get => GetValue(PriorityProperty); set => SetValue(PriorityProperty, value); }

    internal Control? OverflowContent { get; set; }
    internal Size InlineSize { get; set; }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) =>
        OverflowContent != null ? InlineSize : base.MeasureOverride(availableSize);
}
