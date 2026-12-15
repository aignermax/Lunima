using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CAP.Avalonia.Controls.ResponsiveToolbar;

/// <summary>Measures natural group widths and presents overflow using the original controls.</summary>
public sealed class PriorityToolbarPanel : Panel
{
    static PriorityToolbarPanel() => AffectsMeasure<PriorityToolbarPanel>(CompactModeProperty);

    private const double GroupSpacing = 6;
    /// <summary>Identifies the existing phone scrolling mode.</summary>
    public static readonly StyledProperty<bool> CompactModeProperty =
        AvaloniaProperty.Register<PriorityToolbarPanel, bool>(nameof(CompactMode));
    private IReadOnlySet<int> _overflow = new HashSet<int>();
    private readonly Flyout _flyout = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
    private readonly StackPanel _overflowRows = new() { Spacing = GroupSpacing };
    private readonly ToolbarOverflowRows _rowPresentation = new();
    private readonly ScrollViewer _overflowScroll;
    private bool _compressed;
    private Size _lastMeasure;
    private double _lastAvailableWidth;
    private ToolbarGroup? _revealedGroup;
    private ToolbarGroup? _focusedGroup;

    /// <summary>Initializes a scroll-free desktop strip and its overflow flyout.</summary>
    public PriorityToolbarPanel()
    {
        ClipToBounds = true;
        _overflowScroll = new ScrollViewer
        {
            Content = _overflowRows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _flyout.Content = _overflowScroll;
        _flyout.Opening += (_, _) => PopulateOverflow();
        _flyout.Closed += (_, _) => RestoreOverflow();
        _overflowRows.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { Flyout: null })
                Dispatcher.UIThread.Post(_flyout.Hide);
        });
        AddHandler(global::Avalonia.Input.InputElement.GotFocusEvent,
            (_, e) =>
            {
                _focusedGroup = (e.Source as Control)?.GetVisualAncestors().OfType<ToolbarGroup>().FirstOrDefault();
                InvalidateMeasure();
            });
        AddHandler(global::Avalonia.Input.InputElement.LostFocusEvent,
            (_, _) =>
            {
                _focusedGroup = null;
                InvalidateMeasure();
            });
    }

    /// <summary>Preserves the phone layout's swipeable toolbar.</summary>
    public bool CompactMode { get => GetValue(CompactModeProperty); set => SetValue(CompactModeProperty, value); }
    /// <summary>Current overflow indices, in semantic group order.</summary>
    public IReadOnlySet<int> OverflowGroups => _overflow;
    private ToolbarGroup[] Groups => Children.OfType<ToolbarGroup>().ToArray();
    private Button OverflowButton => Children.OfType<Button>().Single();

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _flyout.Hide();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Keeps a tour target inline while other groups yield their space.</summary>
    public void Reveal(Control? target)
    {
        var group = target?.GetVisualAncestors().OfType<ToolbarGroup>().FirstOrDefault();
        if (group == _revealedGroup) return;
        _revealedGroup = group;
        InvalidateMeasure();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var groups = Groups;
        if (_flyout.IsOpen && availableSize.Width == _lastAvailableWidth) return _lastMeasure;
        if (_flyout.IsOpen) _flyout.Hide();
        _lastAvailableWidth = availableSize.Width;
        OverflowButton.Flyout = _flyout;
        OverflowButton.IsVisible = true;
        OverflowButton.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        var buttonWidth = OverflowButton.DesiredSize.Width + GroupSpacing;
        var recoveryMargin = OverflowButton.DesiredSize.Width;
        MeasureGroups(groups, availableSize.Height, false);
        var fullWidth = groups.Sum(g => g.DesiredSize.Width + GroupSpacing);
        var compress = !CompactMode && fullWidth + (_compressed ? recoveryMargin : 0) > availableSize.Width;
        if (compress) MeasureGroups(groups, availableSize.Height, true);
        _compressed = compress;
        var measures = groups.Select(g => new ToolbarGroupMeasure(
            g.DesiredSize.Width + GroupSpacing,
            g == _revealedGroup || g == _focusedGroup ? int.MaxValue : g.Priority, CountActions(g))).ToArray();
        var restoringTarget = groups.Where((_, i) => _overflow.Contains(i))
            .Any(g => g == _revealedGroup || g == _focusedGroup);
        _overflow = CompactMode ? new HashSet<int>() : ToolbarLayout.Calculate(
            availableSize.Width, measures, buttonWidth, _overflow, restoringTarget ? 0 : recoveryMargin);
        OverflowButton.IsVisible = _overflow.Count > 0;
        var width = measures.Where((_, i) => !_overflow.Contains(i)).Sum(g => g.Width)
            + (_overflow.Count > 0 ? buttonWidth : 0);
        _lastMeasure = new Size(Math.Min(availableSize.Width, width), groups.Max(g => g.DesiredSize.Height));
        return _lastMeasure;
    }

    private static int CountActions(ToolbarGroup group) => group.GetVisualDescendants()
        .Count(c => c is Button or ToggleButton or ComboBox && c.IsEffectivelyVisible);

    private static void MeasureGroups(ToolbarGroup[] groups, double height, bool compressed)
    {
        foreach (var group in groups)
        {
            foreach (var label in group.GetVisualDescendants().OfType<Control>()
                         .Where(c => c.Classes.Contains("responsiveLabel") && c.IsVisible == compressed).ToArray())
            {
                label.IsVisible = !compressed;
                // The group's cached measure stays valid otherwise and would report the previous
                // width, so successive passes alternate between compressed and full layouts.
                foreach (var ancestor in label.GetVisualAncestors().OfType<Control>())
                {
                    ancestor.InvalidateMeasure();
                    if (ancestor == group) break;
                }
            }
            group.Measure(new Size(double.PositiveInfinity, height));
            group.InlineSize = group.DesiredSize;
        }
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        var groups = Groups;
        for (var i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            var width = group.DesiredSize.Width;
            group.IsHitTestVisible = !_overflow.Contains(i);
            group.Arrange(new Rect(_overflow.Contains(i) ? -width - GroupSpacing : x, 0, width, finalSize.Height));
            if (!_overflow.Contains(i)) x += width + GroupSpacing;
        }
        if (_overflow.Count > 0)
            OverflowButton.Arrange(new Rect(x, 0, OverflowButton.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    private void PopulateOverflow()
    {
        if (TopLevel.GetTopLevel(this) is { } top)
            _overflowScroll.MaxHeight = Math.Max(0, top.ClientSize.Height - Bounds.Height - 2 * GroupSpacing);
        var groups = Groups;
        foreach (var index in _overflow.Order())
        {
            var group = groups[index];
            if (group.Content is not Control content) continue;
            group.OverflowContent = content;
            group.Content = null;
            content.DataContext = DataContext;
            _rowPresentation.Expand(content);
            _overflowRows.Children.Add(content);
        }
    }

    private void RestoreOverflow()
    {
        _overflowRows.Children.Clear();
        _rowPresentation.Restore();
        foreach (var group in Groups)
        {
            if (group.OverflowContent is not { } content) continue;
            group.OverflowContent = null;
            group.Content = content;
            content.ClearValue(DataContextProperty);
        }
        InvalidateMeasure();
    }
}
