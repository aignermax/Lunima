using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// The interactive cut-away wafer. Hover a part to read what it is, click to inspect it, drag the
/// handles on the cut face to change the core thickness or the waveguide width (Shift for fine
/// steps, Esc to cancel), or use the arrow keys on the selected core. The stack builds up when a
/// process is shown and light glows in the core. Everything is custom-drawn, so it also runs in the
/// browser build, and the animation only ticks while the control is on screen.
/// </summary>
public sealed class ProcessCutAwayCanvas : Control
{
    /// <summary>The cut-away view model.</summary>
    public static readonly StyledProperty<ProcessCutAwayViewModel?> EditorProperty =
        AvaloniaProperty.Register<ProcessCutAwayCanvas, ProcessCutAwayViewModel?>(nameof(Editor));

    /// <summary>True (default): animate; tests set false and scrub the progress properties.</summary>
    public static readonly StyledProperty<bool> AutoPlayProperty =
        AvaloniaProperty.Register<ProcessCutAwayCanvas, bool>(nameof(AutoPlay), true);

    /// <summary>Build-up progress, 0 (empty) to 1 (stack in place).</summary>
    public static readonly StyledProperty<double> BuildProgressProperty =
        AvaloniaProperty.Register<ProcessCutAwayCanvas, double>(nameof(BuildProgress), coerce: (_, v) => Math.Clamp(v, 0, 1));

    /// <summary>Phase of the light animation, 0 to 1.</summary>
    public static readonly StyledProperty<double> GlowPhaseProperty =
        AvaloniaProperty.Register<ProcessCutAwayCanvas, double>(nameof(GlowPhase), 0.35);

    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(33);
    private const double BuildSeconds = 1.1;
    private const double GlowSeconds = 2.6;

    private readonly DispatcherTimer _timer = new() { Interval = Tick };
    private CutAwayPainter? _primitives;
    private CutAwayScenePainter? _painter;
    private CutAwayGeometry? _geometry;
    private CutAwayHandle? _hoverHandle;
    private DragState? _drag;
    private Point? _pointer;
    private ProcessCutAwayViewModel? _subscribed;

    static ProcessCutAwayCanvas()
    {
        AffectsRender<ProcessCutAwayCanvas>(BuildProgressProperty, GlowPhaseProperty);
        FocusableProperty.OverrideDefaultValue<ProcessCutAwayCanvas>(true);
    }

    /// <summary>Creates the canvas.</summary>
    public ProcessCutAwayCanvas()
    {
        _timer.Tick += (_, _) => Advance();
        ClipToBounds = true;
    }

    /// <summary>The cut-away view model.</summary>
    public ProcessCutAwayViewModel? Editor { get => GetValue(EditorProperty); set => SetValue(EditorProperty, value); }

    /// <summary>True (default): animate.</summary>
    public bool AutoPlay { get => GetValue(AutoPlayProperty); set => SetValue(AutoPlayProperty, value); }

    /// <summary>Build-up progress, 0 to 1.</summary>
    public double BuildProgress { get => GetValue(BuildProgressProperty); set => SetValue(BuildProgressProperty, value); }

    /// <summary>Phase of the light animation, 0 to 1.</summary>
    public double GlowPhase { get => GetValue(GlowPhaseProperty); set => SetValue(GlowPhaseProperty, value); }

    /// <summary>The layout last drawn; exposed for tests that point at a part or handle.</summary>
    public CutAwayGeometry? Geometry => _geometry;

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var scene = Editor?.Scene;
        if (scene == null || scene.Parts.Count == 0)
            return;
        _primitives ??= new CutAwayPainter(this);
        _painter ??= new CutAwayScenePainter(_primitives);
        _geometry = CutAwayLayout.Compute(scene, Bounds.Size, BuildProgress, _drag?.Scale);
        var active = _drag?.Handle ?? _hoverHandle;
        var state = new CutAwayViewState(Editor!.HoveredPartId, Editor.SelectedPartId,
            active == null ? null : _geometry.Handles.FirstOrDefault(h => h.Field == active.Field), _drag != null, GlowPhase);
        _painter.Paint(context, _geometry, scene, state);
        PaintOverlay(context, scene, state);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorProperty)
            Subscribe(change.GetNewValue<ProcessCutAwayViewModel?>());
        else if (change.Property == AutoPlayProperty)
            UpdateTimer();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateTimer();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        _pointer = point;
        if (_drag is { } drag)
        {
            Drag(drag, point, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
        UpdateHover(point);
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        var point = e.GetPosition(this);
        var geometry = _geometry ?? Layout();
        if (geometry?.HandleAt(point, CutAwayPainter.HandleHitRadius) is { } handle && StartDrag(handle, point, geometry.Scale))
        {
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (geometry?.HitTest(point) is { } part)
            Editor.SelectedPartId = part;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == null)
            return;
        FinishDrag(cancel: false);
        e.Pointer.Capture(null);
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag != null)
            FinishDrag(cancel: false);
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointer = null;
        _hoverHandle = null;
        if (_drag == null && Editor != null)
            Editor.HoveredPartId = null;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor == null)
            return;
        var fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.Key == Key.Escape && _drag != null)
            FinishDrag(cancel: true);
        else if (Editor.SelectedPartId == StackPartIds.Waveguide && ArrowField(e.Key) is { } arrow)
            Editor.Nudge(arrow.Field, arrow.Direction, fine);
        else
            return;
        e.Handled = true;
    }

    /// <summary>Starts a drag on <paramref name="handle"/> as a pointer press would; used by tests.</summary>
    public bool StartDrag(CutAwayHandle handle, Point point, double scale)
    {
        if (Editor == null || !Editor.BeginDrag(handle.Field))
            return false;
        var start = Editor.ValueOf(handle.Field)
            ?? (handle.Vertical ? SchematicScale.ThicknessNm(SchematicScale.UndeclaredThicknessPx)
                                : SchematicScale.WidthUm(SchematicScale.UndeclaredWidthPx));
        _drag = new DragState(handle, point, start, scale);
        InvalidateVisual();
        return true;
    }

    /// <summary>Moves the active drag to <paramref name="point"/> as a pointer move would; used by tests.</summary>
    public void Drag(DragState drag, Point point, bool fine)
    {
        if (fine != drag.Fine)
            drag = _drag = drag with { StartPoint = point, StartValue = Editor?.ValueOf(drag.Handle.Field) ?? drag.StartValue, Fine = fine };
        var pixels = drag.Handle.Vertical ? drag.StartPoint.Y - point.Y : point.X - drag.StartPoint.X;
        Editor?.DragTo(ProcessValueSpecs.Of(drag.Handle.Field).AfterDrag(drag.StartValue, pixels, fine), fine);
        InvalidateVisual();
    }

    /// <summary>The drag in progress, or null.</summary>
    public DragState? ActiveDrag => _drag;

    /// <summary>Ends the active drag, keeping (one undo step) or cancelling the change.</summary>
    public void FinishDrag(bool cancel)
    {
        if (cancel)
            Editor?.CancelDrag();
        else
            Editor?.EndDrag();
        _drag = null;
        InvalidateVisual();
    }

    private void UpdateHover(Point point)
    {
        var geometry = _geometry ?? Layout();
        if (geometry == null || Editor == null)
            return;
        _hoverHandle = geometry.HandleAt(point, CutAwayPainter.HandleHitRadius);
        var part = _hoverHandle == null ? geometry.HitTest(point) : StackPartIds.Waveguide;
        Editor.HoveredPartId = part;
        Cursor = _hoverHandle != null
            ? new Cursor(_hoverHandle.Vertical ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast)
            : part != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    private void PaintOverlay(DrawingContext context, ProcessStackScene scene, CutAwayViewState state)
    {
        if (state.ActiveHandle is { } handle)
        {
            _painter!.PaintHandleReadout(context, handle, state.Dragging, ReadoutText(handle, state.Dragging, out var atLimit), atLimit);
            return;
        }
        if (_pointer is not { } pointer || state.HoveredPartId == null)
            return;
        var part = scene.Parts.FirstOrDefault(p => p.Id == state.HoveredPartId);
        if (part == null)
            return;
        var text = StackPartTexts.For(part, scene);
        _primitives!.Card(context, pointer, new Rect(Bounds.Size), text.Title, CutAwayScenePainter.CardLines(part, text));
    }

    private string ReadoutText(CutAwayHandle handle, bool dragging, out bool atLimit)
    {
        atLimit = false;
        if (!dragging)
            return StackPartTexts.T(handle.Vertical ? "Handle.Thickness" : "Handle.Width");
        var value = Editor?.ValueOf(handle.Field);
        var range = Editor?.RangeOf(handle.Field);
        atLimit = value != null && range != null && (value <= range.Value.Min || value >= range.Value.Max);
        var text = ProcessValueEditor.Format(handle.Field, value) + " " + ProcessValueSpecs.Of(handle.Field).Unit;
        return atLimit ? text + " · " + StackPartTexts.T("Handle.Limit") : text;
    }

    private CutAwayGeometry? Layout() =>
        Editor?.Scene is { Parts.Count: > 0 } scene ? _geometry = CutAwayLayout.Compute(scene, Bounds.Size, BuildProgress) : null;

    private static (ProcessValueField Field, int Direction)? ArrowField(Key key) => key switch
    {
        Key.Up => (ProcessValueField.CoreThicknessNm, 1),
        Key.Down => (ProcessValueField.CoreThicknessNm, -1),
        Key.Right => (ProcessValueField.WidthUm, 1),
        Key.Left => (ProcessValueField.WidthUm, -1),
        _ => null,
    };

    private void Subscribe(ProcessCutAwayViewModel? editor)
    {
        if (_subscribed != null)
            _subscribed.PropertyChanged -= OnEditorChanged;
        _subscribed = editor;
        if (editor != null)
            editor.PropertyChanged += OnEditorChanged;
        RestartBuild();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProcessCutAwayViewModel.Scene) && sender is ProcessCutAwayViewModel vm
            && _geometry == null && vm.Scene.Parts.Count > 0)
            RestartBuild();
        InvalidateVisual();
    }

    private void RestartBuild()
    {
        _geometry = null;
        if (AutoPlay)
            BuildProgress = 0;
        InvalidateVisual();
    }

    private void UpdateTimer()
    {
        if (AutoPlay && VisualRoot != null)
            _timer.Start();
        else
            _timer.Stop();
    }

    private void Advance()
    {
        var seconds = Tick.TotalSeconds;
        if (BuildProgress < 1)
            BuildProgress += seconds / BuildSeconds;
        GlowPhase = (GlowPhase + seconds / GlowSeconds) % 1;
    }

    /// <summary>A drag in progress: the handle, where it started and the scale kept for it.</summary>
    /// <param name="Handle">The dragged handle.</param>
    /// <param name="StartPoint">Pointer position at the start.</param>
    /// <param name="StartValue">Value at the start.</param>
    /// <param name="Scale">Layout scale kept during the drag.</param>
    /// <param name="Fine">True while Shift is held; switching restarts the count from the current value.</param>
    public sealed record DragState(CutAwayHandle Handle, Point StartPoint, double StartValue, double Scale, bool Fine = false);
}
