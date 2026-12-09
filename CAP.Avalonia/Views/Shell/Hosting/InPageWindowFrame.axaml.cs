using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>
/// A window drawn inside the page: title bar, close button, draggable, Escape closes it. Placed on
/// a <see cref="Canvas"/> by <see cref="InPageDialogPresenter"/>. Tab cycles inside it and editor
/// shortcuts do not fire from it, as with a separate desktop window.
/// </summary>
public partial class InPageWindowFrame : UserControl
{
    private const double ScreenMargin = 16;
    private readonly Control? _initialFocus;
    private Control? _host;
    private Point? _dragStart;
    private bool _closed;

    /// <summary>Raised once when the frame closes.</summary>
    public event EventHandler? Closed;

    /// <summary>Creates an empty frame; used by the XAML loader and previews.</summary>
    public InPageWindowFrame() => InitializeComponent();

    /// <summary>Creates a frame for <paramref name="request"/>.</summary>
    public InPageWindowFrame(ShellDialogRequest request) : this()
    {
        TitleText.Text = request.Title;
        Body.Content = request.Content;
        Width = request.Width;
        if (request.Height is { } height)
            Height = height;
        _initialFocus = request.InitialFocus;
        AddHandler(KeyDownEvent, OnKeyDownInside, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(KeyUpEvent, (_, e) => e.Handled = true, RoutingStrategies.Bubble);
    }

    /// <summary>The frame's title.</summary>
    public string? Title => TitleText.Text;

    /// <summary>Closes the frame; later calls do nothing.</summary>
    public void Close()
    {
        if (_closed)
            return;
        _closed = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = Parent as Control;
        if (_host != null)
            _host.PropertyChanged += OnHostPropertyChanged;
        Dispatcher.UIThread.Post(PlaceAndFocus, DispatcherPriority.Loaded);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_host != null)
            _host.PropertyChanged -= OnHostPropertyChanged;
        _host = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Fits the frame into its canvas, centres it and focuses its default control.</summary>
    private void PlaceAndFocus()
    {
        if (_host is not { } host)
            return;
        var area = host.Bounds.Size;
        LimitSize(area);
        Measure(area);
        var size = DesiredSize;
        Canvas.SetLeft(this, Math.Max(ScreenMargin, (area.Width - size.Width) / 2));
        Canvas.SetTop(this, Math.Max(ScreenMargin, (area.Height - size.Height) / 3));
        FocusContent();
    }

    /// <summary>The requested control, else the first focusable one, so the content sees its keys.</summary>
    private void FocusContent()
    {
        if (_initialFocus?.Focus() == true)
            return;
        var first = Body.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(element => element.Focusable && element.IsEffectivelyVisible && element.IsEffectivelyEnabled);
        if (first?.Focus() != true)
            Focus();
    }

    private void LimitSize(Size area)
    {
        MaxWidth = Math.Max(0, area.Width - 2 * ScreenMargin);
        MaxHeight = Math.Max(0, area.Height - 2 * ScreenMargin);
    }

    /// <summary>Keeps the frame on the page when the browser window shrinks.</summary>
    private void OnHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != BoundsProperty || _host is not { } host)
            return;
        var area = host.Bounds.Size;
        LimitSize(area);
        var width = Math.Min(Bounds.Width, MaxWidth);
        var height = Math.Min(Bounds.Height, MaxHeight);
        Canvas.SetLeft(this, Math.Clamp(Canvas.GetLeft(this), 0, Math.Max(0, area.Width - width)));
        Canvas.SetTop(this, Math.Clamp(Canvas.GetTop(this), 0, Math.Max(0, area.Height - height)));
    }

    /// <summary>
    /// Keys stop at the frame, as at a desktop dialog's window edge, so editor shortcuts do not
    /// fire behind it. Enter presses the default button and Escape the cancel button (or closes
    /// the frame), as a desktop dialog does. Keys that type into a text box pass on unhandled:
    /// the browser drops the text of a handled key, and the shell ignores keys while a text box
    /// has focus.
    /// </summary>
    private void OnKeyDownInside(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            Press(button => button.IsDefault);
        else if (e.Key == Key.Escape)
            PressCancelOrClose();
        else if (e.Source is TextBox && MayTypeText(e))
            return;
        e.Handled = true;
    }

    private void PressCancelOrClose()
    {
        if (!Press(button => button.IsCancel))
            Close();
    }

    /// <summary>
    /// False for function keys and command chords (Ctrl, Cmd). Ctrl+Alt is AltGr on Windows and
    /// types characters such as @ on a German keyboard.
    /// </summary>
    private static bool MayTypeText(KeyEventArgs e)
    {
        if (e.Key is >= Key.F1 and <= Key.F24 || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            return false;
        return !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt);
    }

    private bool Press(Func<Button, bool> role)
    {
        var button = this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(candidate => role(candidate) && candidate.IsEffectivelyVisible && candidate.IsEffectivelyEnabled);
        if (button == null)
            return false;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (button.Command?.CanExecute(button.CommandParameter) == true)
            button.Command.Execute(button.CommandParameter);
        return true;
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        _dragStart = e.GetPosition(this);
        e.Pointer.Capture(TitleBar);
        e.Handled = true;
    }

    private void OnTitleBarMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _host is not { } host)
            return;
        var position = e.GetPosition(host) - start;
        var maxLeft = Math.Max(0, host.Bounds.Width - Bounds.Width);
        var maxTop = Math.Max(0, host.Bounds.Height - Bounds.Height);
        Canvas.SetLeft(this, Math.Clamp(position.X, 0, maxLeft));
        Canvas.SetTop(this, Math.Clamp(position.Y, 0, maxTop));
    }

    private void OnTitleBarReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragStart = null;
        e.Pointer.Capture(null);
    }
}
