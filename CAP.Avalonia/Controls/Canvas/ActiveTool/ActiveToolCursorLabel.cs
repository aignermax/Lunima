using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace CAP.Avalonia.Controls.Canvas.ActiveTool;

/// <summary>
/// Small chip that follows the mouse over the canvas and names the active tool
/// ("Inspect modes · Esc"). It is a sibling overlay of the canvas, not part of the canvas
/// drawing: a pointer move only shifts this chip's render transform, so the (possibly large)
/// design is never repainted for it. Invisible while <see cref="Text"/> is empty (Select),
/// while the pointer is outside the canvas, and for touch input, which has no hover cursor.
/// </summary>
public sealed class ActiveToolCursorLabel : Border
{
    /// <summary>The element whose pointer moves the chip follows (the design canvas).</summary>
    public static readonly StyledProperty<InputElement?> TargetProperty =
        AvaloniaProperty.Register<ActiveToolCursorLabel, InputElement?>(nameof(Target));

    /// <summary>The label text; empty hides the chip.</summary>
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<ActiveToolCursorLabel, string?>(nameof(Text));

    /// <summary>Gap between the pointer hotspot and the chip, right of and below the cursor glyph.</summary>
    private const double CursorOffsetX = 16;
    private const double CursorOffsetY = 18;

    private readonly TextBlock _textBlock = new();
    private readonly TranslateTransform _offset = new();
    private bool _pointerInside;
    private Point _pointer;

    static ActiveToolCursorLabel()
    {
        TargetProperty.Changed.AddClassHandler<ActiveToolCursorLabel>((label, e) =>
            label.OnTargetChanged(e.OldValue as InputElement, e.NewValue as InputElement));
        TextProperty.Changed.AddClassHandler<ActiveToolCursorLabel>((label, _) =>
        {
            label.Refresh();
            label.Reposition();
        });
    }

    /// <summary>Creates a hidden, hit-test-invisible chip anchored at the top-left of its parent.</summary>
    public ActiveToolCursorLabel()
    {
        IsHitTestVisible = false;
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RenderTransform = _offset;
        Child = _textBlock;
    }

    /// <inheritdoc cref="TargetProperty"/>
    public InputElement? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <inheritdoc cref="TextProperty"/>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Current top-left of the chip in its parent's coordinates.</summary>
    public Point Offset => new(_offset.X, _offset.Y);

    private void OnTargetChanged(InputElement? oldTarget, InputElement? newTarget)
    {
        if (oldTarget != null)
        {
            oldTarget.RemoveHandler(PointerMovedEvent, OnPointerMoved);
            oldTarget.RemoveHandler(PointerExitedEvent, OnPointerExited);
        }
        if (newTarget != null)
        {
            // handledEventsToo: the canvas marks presses handled, drags must still move the chip.
            newTarget.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
            newTarget.AddHandler(PointerExitedEvent, OnPointerExited, RoutingStrategies.Direct, handledEventsToo: true);
        }
        _pointerInside = false;
        Refresh();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch || Parent is not Visual parent)
        {
            _pointerInside = false;
            Refresh();
            return;
        }
        _pointer = e.GetPosition(parent);
        var wasInside = _pointerInside;
        _pointerInside = true;
        // In Select there is no label: keep only the position, so a tool chosen by key shows up in place.
        if (string.IsNullOrEmpty(Text)) return;
        Reposition();
        if (!wasInside) Refresh();
    }

    /// <summary>The first layout gives the chip its size: clamp again with the real width and height.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Reposition();
    }

    private void Reposition()
    {
        if (Parent is not Visual parent) return;
        _offset.X = Clamp(_pointer.X + CursorOffsetX, parent.Bounds.Width - Bounds.Width);
        _offset.Y = Clamp(_pointer.Y + CursorOffsetY, parent.Bounds.Height - Bounds.Height);
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        _pointerInside = false;
        Refresh();
    }

    /// <summary>Keeps the chip inside the canvas near the right and bottom edges.</summary>
    private static double Clamp(double value, double max) => Math.Max(0, Math.Min(value, Math.Max(0, max)));

    private void Refresh()
    {
        _textBlock.Text = Text;
        IsVisible = _pointerInside && !string.IsNullOrEmpty(Text);
    }
}
