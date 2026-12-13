using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CAP.Avalonia.Controls.ProcessCutAway;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;

namespace CAP.Avalonia.Controls.ProcessCutAway.TopView;

/// <summary>A drag handle of a top-view inset.</summary>
/// <param name="Field">The value it changes.</param>
/// <param name="Center">Position in control coordinates.</param>
/// <param name="Vertical">True when the drag runs mostly up/down, for the cursor.</param>
public sealed record InsetHandle(ProcessValueField Field, Point Center, bool Vertical);

/// <summary>
/// A top-view inset of the process window (tightest bend, minimum gap): true to scale in the top
/// view, with handles that drag a process value. The scale is kept while a handle is dragged, so the
/// handle stays under the pointer; a click elsewhere selects the part the inset describes.
/// </summary>
public abstract class TopViewInsetBase : Control
{
    /// <summary>The cut-away view model.</summary>
    public static readonly StyledProperty<ProcessCutAwayViewModel?> EditorProperty =
        AvaloniaProperty.Register<TopViewInsetBase, ProcessCutAwayViewModel?>(nameof(Editor));

    private CutAwayPainter? _painter;
    private ProcessCutAwayViewModel? _subscribed;
    private InsetHandle? _hover;
    private InsetHandle? _dragging;
    private double? _frozenScale;

    static TopViewInsetBase() => FocusableProperty.OverrideDefaultValue<TopViewInsetBase>(true);

    /// <summary>Sets up clipping.</summary>
    protected TopViewInsetBase() => ClipToBounds = true;

    /// <summary>The cut-away view model.</summary>
    public ProcessCutAwayViewModel? Editor { get => GetValue(EditorProperty); set => SetValue(EditorProperty, value); }

    /// <summary>Pixels per µm last drawn.</summary>
    public double Scale { get; private set; }

    /// <summary>The handles last drawn; exposed for tests.</summary>
    public IReadOnlyList<InsetHandle> Handles { get; private set; } = Array.Empty<InsetHandle>();

    /// <summary>The part a click on the inset selects.</summary>
    protected abstract string PartId { get; }

    /// <summary>Lays out the inset; returns the scale used and the handles.</summary>
    protected abstract (double Scale, IReadOnlyList<InsetHandle> Handles) Arrange(ProcessCutAwayViewModel editor, Size size, double? frozenScale);

    /// <summary>Paints the inset laid out by the last <see cref="Arrange"/>.</summary>
    protected abstract void Paint(DrawingContext context, CutAwayPainter painter, ProcessCutAwayViewModel editor, InsetHandle? active, bool dragging);

    /// <summary>The raw value a handle has when the pointer is at <paramref name="point"/>.</summary>
    protected abstract double ValueAt(InsetHandle handle, Point point);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Editor is not { } editor || editor.Scene.Parts.Count == 0)
            return;
        _painter ??= new CutAwayPainter(this);
        (Scale, Handles) = Arrange(editor, Bounds.Size, _frozenScale);
        var active = _dragging ?? _hover;
        Paint(context, _painter, editor, active, _dragging != null);
        foreach (var handle in Handles)
            _painter.Handle(context, handle.Center, handle.Vertical, handle.Field == active?.Field);
    }

    /// <summary>Starts dragging <paramref name="handle"/> as a press would; used by tests.</summary>
    public bool StartDrag(InsetHandle handle)
    {
        if (Editor == null || !Editor.BeginDrag(handle.Field))
            return false;
        _dragging = handle;
        _frozenScale = Scale;
        InvalidateVisual();
        return true;
    }

    /// <summary>Moves the drag to <paramref name="point"/> as a pointer move would; used by tests.</summary>
    public void DragTo(Point point, bool fine)
    {
        if (_dragging == null)
            return;
        Editor?.DragTo(ValueAt(_dragging, point), fine);
        InvalidateVisual();
    }

    /// <summary>Ends the drag, keeping or cancelling the change.</summary>
    public void FinishDrag(bool cancel)
    {
        if (_dragging == null)
            return;
        if (cancel)
            Editor?.CancelDrag();
        else
            Editor?.EndDrag();
        _dragging = null;
        _frozenScale = null;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != EditorProperty)
            return;
        if (_subscribed != null)
            _subscribed.PropertyChanged -= OnEditorChanged;
        _subscribed = change.GetNewValue<ProcessCutAwayViewModel?>();
        if (_subscribed != null)
            _subscribed.PropertyChanged += OnEditorChanged;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_dragging != null)
        {
            DragTo(point, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
        _hover = HandleAt(point);
        Cursor = _hover == null ? Cursor.Default
            : new Cursor(_hover.Vertical ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast);
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        if (HandleAt(e.GetPosition(this)) is { } handle && StartDrag(handle))
        {
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        Editor.SelectedPartId = PartId;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging == null)
            return;
        FinishDrag(cancel: false);
        e.Pointer.Capture(null);
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FinishDrag(cancel: false);
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape || _dragging == null)
            return;
        FinishDrag(cancel: true);
        e.Handled = true;
    }

    private InsetHandle? HandleAt(Point point)
    {
        foreach (var handle in Handles)
        {
            var delta = handle.Center - point;
            if (delta.X * delta.X + delta.Y * delta.Y <= CutAwayPainter.HandleHitRadius * CutAwayPainter.HandleHitRadius)
                return handle;
        }
        return null;
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();
}
