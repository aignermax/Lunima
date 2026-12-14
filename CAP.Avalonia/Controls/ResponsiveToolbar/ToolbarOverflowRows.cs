using Avalonia.Controls;
using Avalonia.Layout;

namespace CAP.Avalonia.Controls.ResponsiveToolbar;

/// <summary>Temporarily gives icon buttons their tooltip labels in the overflow flyout.</summary>
internal sealed class ToolbarOverflowRows
{
    private readonly List<(Button Button, object? Content)> _contents = new();
    private readonly List<StackPanel> _panels = new();

    /// <summary>Exposes short action labels without replacing commands or click handlers.</summary>
    public void Expand(Control content)
    {
        if (content is not StackPanel panel) return;
        _panels.Add(panel);
        panel.Orientation = Orientation.Vertical;
        foreach (var button in panel.Children.OfType<Button>())
        {
            if (button.Content is not Control icon || ToolTip.GetTip(button) is not string label) continue;
            _contents.Add((button, icon));
            button.Content = null;
            button.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { icon, new TextBlock { Text = label.Split(" — ", 2)[0],
                    VerticalAlignment = VerticalAlignment.Center } }
            };
        }
    }

    /// <summary>Restores horizontal groups and their original button contents.</summary>
    public void Restore()
    {
        foreach (var (button, content) in _contents)
        {
            if (button.Content is StackPanel row) row.Children.Clear();
            button.Content = content;
        }
        foreach (var panel in _panels) panel.Orientation = Orientation.Horizontal;
        _contents.Clear();
        _panels.Clear();
    }
}
