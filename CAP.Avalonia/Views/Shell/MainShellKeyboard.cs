using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using CAP.Avalonia.Behaviors;
using CAP.Avalonia.Controls;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// The editor's window-wide keyboard shortcuts. Attached to the shell's top level (the desktop
/// window or the browser surface) rather than to the shell itself, so a shortcut also fires when
/// nothing inside the editor has focus — the behaviour <c>Window.OnKeyDown</c> used to give.
/// </summary>
internal sealed class MainShellKeyboard
{
    private readonly Control _shell;
    private readonly DesignCanvas _canvas;
    private readonly Func<(double Width, double Height)> _viewportSize;
    private readonly Func<bool> _closeFeedbackPanel;
    private readonly List<KeyBinding> _movedBindings = new();
    private TopLevel? _topLevel;

    /// <summary>Creates the shortcut handler for <paramref name="shell"/> and its canvas.</summary>
    /// <param name="shell">The editor shell.</param>
    /// <param name="canvas">The design canvas.</param>
    /// <param name="viewportSize">The canvas viewport size, for zoom to fit.</param>
    /// <param name="closeFeedbackPanel">Closes the feedback panel; false when it was not open.</param>
    public MainShellKeyboard(Control shell, DesignCanvas canvas, Func<(double Width, double Height)> viewportSize,
        Func<bool>? closeFeedbackPanel = null)
    {
        (_shell, _canvas, _viewportSize) = (shell, canvas, viewportSize);
        _closeFeedbackPanel = closeFeedbackPanel ?? (() => false);
    }

    /// <summary>
    /// Hooks the shortcuts and the shell's key bindings into <paramref name="topLevel"/>. Key bindings
    /// move to the top level because Avalonia only collects bindings along the focused element's
    /// ancestors, which would skip the shell while the top level itself holds focus.
    /// </summary>
    public void Attach(TopLevel topLevel)
    {
        Detach();
        _topLevel = topLevel;
        OpenLightDismissPopups.EnsureTracking();
        topLevel.AddHandler(InputElement.KeyDownEvent, OnPreviewHistoryShortcut, RoutingStrategies.Tunnel);
        topLevel.AddHandler(InputElement.KeyDownEvent, OnPreviewHomeEscape, RoutingStrategies.Tunnel);
        topLevel.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
        _movedBindings.AddRange(_shell.KeyBindings);
        _shell.KeyBindings.Clear();
        topLevel.KeyBindings.AddRange(_movedBindings);
    }

    /// <summary>Removes the handlers and returns the key bindings to the shell.</summary>
    public void Detach()
    {
        if (_topLevel is not { } topLevel)
            return;
        topLevel.RemoveHandler(InputElement.KeyDownEvent, OnPreviewHistoryShortcut);
        topLevel.RemoveHandler(InputElement.KeyDownEvent, OnPreviewHomeEscape);
        topLevel.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        foreach (var binding in _movedBindings)
            topLevel.KeyBindings.Remove(binding);
        _shell.KeyBindings.AddRange(_movedBindings);
        _movedBindings.Clear();
        _topLevel = null;
    }

    private MainViewModel? ViewModel => _shell.DataContext as MainViewModel;

    private IInputElement? FocusedElement => _topLevel?.FocusManager?.GetFocusedElement();

    /// <summary>
    /// Ctrl+Z/Ctrl+Y a focused text field cannot use itself go to the design history. Focus stays
    /// in a properties field after Enter, and the TextBox marks the shortcut handled even with
    /// nothing to undo — so design edits looked un-undoable until the user clicked the canvas.
    /// </summary>
    private void OnPreviewHistoryShortcut(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || ViewModel is not { } mainVm)
            return;
        if (TextHistoryOf(FocusedElement, mainVm) is not var (canUndo, canRedo))
            return;
        if (e.Key == Key.Z && !canUndo)
            mainVm.UndoCommand.Execute(null);
        else if (e.Key == Key.Y && !canRedo)
            mainVm.RedoCommand.Execute(null);
        else
            return;
        e.Handled = true;
    }

    /// <summary>
    /// Whether the focused text field has its own undo/redo, or null when it is no text field of
    /// the shell. The design-text editor defers to the design history while its text equals the
    /// design (right after Ctrl+Enter): undoing the text there would only diverge from the canvas.
    /// </summary>
    private static (bool CanUndo, bool CanRedo)? TextHistoryOf(IInputElement? focused, MainViewModel mainVm)
    {
        // In-page dialogs and the feedback text keep their own undo: Ctrl+Z there never edits the design.
        if (focused is not Control control || control.FindAncestorOfType<Hosting.InPageWindowFrame>() != null
            || control.FindAncestorOfType<Feedback.FeedbackPanel>() != null)
            return null;
        if (control is TextBox textBox)
            return (textBox.CanUndo, textBox.CanRedo);
        if (control is not AvaloniaEdit.Editing.TextArea { Document: { } document } textArea)
            return null;
        if (textArea.FindAncestorOfType<Panels.DesignTextPanel>() != null && !mainVm.DesignText.HasUnappliedEdits)
            return (false, false);
        return (document.UndoStack.CanUndo, document.UndoStack.CanRedo);
    }

    private static bool IsSaveOrHistory(KeyEventArgs e) =>
        e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key is Key.S or Key.Z or Key.Y;

    /// <summary>
    /// The shell shortcuts that still apply while the code pane is in its own window, where the
    /// shell's top-level handlers do not see the keys: Ctrl+Z/Ctrl+Y (to the design history on the
    /// same terms as docked), Ctrl+S and Ctrl+Shift+Y. Returns true when the key was handled.
    /// </summary>
    internal static bool HandleCodeWindowShortcut(MainViewModel mainVm, IInputElement? focused, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return false;
        if (e.Key == Key.Y && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            mainVm.DesignText.ToggleCommand.Execute(null);
        else if (e.Key == Key.S)
            mainVm.SaveDesignCommand.Execute(null);
        else if (e.Key is Key.Z or Key.Y)
            return RouteHistory(mainVm, e.Key, TextHistoryOf(focused, mainVm) ?? (false, false));
        else
            return false;
        return true;
    }

    /// <summary>Undo/redo the text field cannot do itself goes to the design history.</summary>
    private static bool RouteHistory(MainViewModel mainVm, Key key, (bool CanUndo, bool CanRedo) text)
    {
        if (key == Key.Z && !text.CanUndo)
            mainVm.UndoCommand.Execute(null);
        else if (key == Key.Y && !text.CanRedo)
            mainVm.RedoCommand.Execute(null);
        else
            return false;
        return true;
    }

    /// <summary>
    /// Esc closes the Home screen on the way down, before the focused control sees it: the canvas
    /// under the dim keeps focus at startup and marks every Esc handled for its own tool reset.
    /// A dialog open in the page above Home and an open menu or flyout keep their own Esc.
    /// </summary>
    private void OnPreviewHomeEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || ViewModel is not { Home.IsHomeVisible: true } mainVm)
            return;
        if (FocusedElement is global::Avalonia.Visual focused && focused.FindAncestorOfType<Hosting.InPageWindowFrame>(includeSelf: true) != null)
            return;
        if (OpenLightDismissPopups.AnyOpenOver(_shell))
            return;
        mainVm.Home.Dismiss();
        e.Handled = true;
    }

    /// <summary>
    /// Window-wide shortcuts. When several meanings of Esc apply, the first match wins:
    /// 1. Home overlay open → <see cref="OnPreviewHomeEscape"/> (tunnel) closes it, unless a
    ///    light-dismiss popup or an in-page dialog keeps its own Esc;
    /// 2. focus inside the feedback panel → the panel closes itself (its own KeyDown, before this handler);
    /// 3. code pane full screen → Esc leaves full screen (the active tool stays);
    /// 4. the canvas sequence: cancel a gesture → drop a pending pin → back to Select → leave group edit;
    /// 5. nothing left to cancel on the canvas → close the open feedback panel. It comes last so the
    ///    non-modal panel never steals an Esc the user meant for the design.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || ViewModel is not { } mainVm)
            return;

        // While the Home screen overlay is shown, canvas shortcuts don't apply.
        if (mainVm.Home.IsHomeVisible)
            return;

        // The full-screen code pane hides the canvas; Esc brings the canvas back from anywhere.
        if (e.Key == Key.Escape && mainVm.DesignText.ExitFullScreen())
        {
            e.Handled = true;
            return;
        }
        // The canvas is hidden in full screen: its tools must not act on a design the user cannot see.
        if (mainVm.DesignText.IsFullScreen && !IsSaveOrHistory(e))
            return;

        // Typing in a code editor (AvaloniaEdit's TextArea is no TextBox) must not trigger canvas tools.
        if (FocusedElement is TextBox or AvaloniaEdit.Editing.TextArea)
            return;
        if (!TryHandleShortcut(mainVm, e))
            return;

        e.Handled = true;
        _canvas.InvalidateVisual();
    }

    private bool TryHandleShortcut(MainViewModel mainVm, KeyEventArgs e)
    {
        var ctrlPressed = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.A when ctrlPressed || e.KeyModifiers.HasFlag(KeyModifiers.Meta):
                mainVm.SelectAllCommand.Execute(null);
                break;
            case Key.N:
                if (ctrlPressed)
                    mainVm.NewProjectCommand.Execute(null);
                break;
            case Key.S:
                if (ctrlPressed)
                    mainVm.SaveDesignCommand.Execute(null);
                else
                    mainVm.SetSelectModeCommand.Execute(null);
                break;
            case Key.C:
                if (ctrlPressed)
                    mainVm.CopySelectedCommand.Execute(null);
                else
                    mainVm.SetConnectModeCommand.Execute(null);
                break;
            case Key.V:
                if (ctrlPressed)
                    mainVm.PasteSelected(_canvas.LastCanvasPosition.X, _canvas.LastCanvasPosition.Y);
                break;
            case Key.D:
                if (!ctrlPressed)
                    mainVm.SetDeleteModeCommand.Execute(null);
                break;
            case Key.Delete:
            case Key.Back:
                mainVm.DeleteSelectedCommand.Execute(null);
                break;
            case Key.Escape:
                if (!_canvas.TryCancelActiveGesture() && !HandleEscape(mainVm))
                    _closeFeedbackPanel();
                break;
            case Key.Z:
                if (ctrlPressed)
                    mainVm.UndoCommand.Execute(null);
                break;
            case Key.Y:
                if (ctrlPressed)
                    mainVm.RedoCommand.Execute(null);
                break;
            case Key.R:
                if (!ctrlPressed)
                    mainVm.RotateSelectedCommand.Execute(null);
                break;
            case Key.G:
                if (!ctrlPressed)
                    ToggleGrid(mainVm, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;
            case Key.F:
                if (!ctrlPressed)
                {
                    var (width, height) = _viewportSize();
                    mainVm.ZoomToFit(width, height);
                }
                break;
            case Key.P:
                if (!ctrlPressed)
                    mainVm.TogglePowerOverlayCommand.Execute(null);
                break;
            case Key.L:
                if (!ctrlPressed)
                    mainVm.RunWorkspaceFromShortcutCommand.Execute(null);
                break;
            default:
                return false;
        }
        return true;
    }

    /// <summary>
    /// Escape after the canvas found no gesture to cancel: a pending connection is dropped, then the
    /// tool returns to Select; only in Select does it leave group edit mode (through the command, for undo).
    /// Returns false when there was nothing to cancel.
    /// </summary>
    private static bool HandleEscape(MainViewModel mainVm)
    {
        if (mainVm.CanvasInteraction.EscapeToSelect())
            return true;
        if (!mainVm.Canvas.IsInGroupEditMode)
            return false;

        if (mainVm.Canvas.CurrentEditGroup != null)
            mainVm.CommandManager.ExecuteCommand(
                new Commands.ExitGroupEditModeCommand(mainVm.Canvas, mainVm.Canvas.CurrentEditGroup));
        else
            mainVm.Canvas.ExitGroupEditMode();
        mainVm.StatusText = "Exited group edit mode";
        return true;
    }

    private static void ToggleGrid(MainViewModel mainVm, bool overlayOnly)
    {
        var canvas = mainVm.Canvas;
        if (overlayOnly)
        {
            canvas.ShowGridOverlay = !canvas.ShowGridOverlay;
            return;
        }

        canvas.GridSnap.Toggle();
        mainVm.StatusText = canvas.GridSnap.IsEnabled
            ? $"Grid snap ON ({canvas.GridSnap.GridSizeMicrometers}µm)"
            : "Grid snap OFF";
    }
}
