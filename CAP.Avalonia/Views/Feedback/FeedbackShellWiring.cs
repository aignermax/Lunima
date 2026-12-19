using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CAP_Contracts.Logger;
using CAP_Core;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels.Feedback;
using CAP.Avalonia.ViewModels.Shell;

namespace CAP.Avalonia.Views.Feedback;

/// <summary>
/// Connects the feedback panel to the editor shell: the toolbar button, the panel overlay, the
/// Ctrl+Shift+F shortcut, active-use tracking and error cues for the reminder dot, and the
/// screenshot source. Input is only observed (handled events too), never consumed.
/// </summary>
internal sealed class FeedbackShellWiring : IDisposable
{
    /// <summary>Opens and closes the panel from anywhere in the editor.</summary>
    public static readonly KeyGesture ToggleGesture = new(Key.F, KeyModifiers.Control | KeyModifiers.Shift);

    private static readonly TimeSpan CueRefreshInterval = TimeSpan.FromSeconds(15);
    private readonly Control _shell;
    private readonly FeedbackToolbarButton _button;
    private readonly FeedbackShellParts _parts;
    private readonly DispatcherTimer _cueTimer;
    private ErrorConsoleService? _console;
    private CompactLayoutViewModel? _compact;

    /// <summary>Wires the panel; call before the shell's key bindings move to its top level.</summary>
    public FeedbackShellWiring(Control shell, FeedbackToolbarButton button, FeedbackPanel panel, FeedbackShellParts parts)
    {
        (_shell, _button, _parts) = (shell, button, parts);
        button.DataContext = parts.ViewModel;
        panel.DataContext = parts.ViewModel;
        parts.Screenshot.Attach(shell, panel);
        panel.ClosedByKeyboard += FocusButton;
        shell.KeyBindings.Add(new KeyBinding { Gesture = ToggleGesture, Command = parts.ViewModel.ToggleCommand });
        shell.AddHandler(InputElement.PointerPressedEvent, OnActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        shell.AddHandler(InputElement.PointerMovedEvent, OnActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        shell.AddHandler(InputElement.PointerWheelChangedEvent, OnActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        shell.AddHandler(InputElement.KeyDownEvent, OnActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        _cueTimer = new DispatcherTimer(CueRefreshInterval, DispatcherPriority.Background, (_, _) => parts.ViewModel.Nudge.Refresh());
        _cueTimer.Start();
    }

    /// <summary>The session's feedback panel model.</summary>
    public FeedbackViewModel ViewModel => _parts.ViewModel;

    /// <summary>Follows errors in <paramref name="console"/> and the phone-width layout.</summary>
    public void Connect(ErrorConsoleService? console, CompactLayoutViewModel compact)
    {
        _console = _parts.Console ?? console;
        if (_console != null)
            _console.EntryAdded += OnLogged;
        _compact = compact;
        _compact.PropertyChanged += OnCompactChanged;
        _button.ShowLabel = !compact.IsCompact;
    }

    /// <summary>Esc reached the shell with nothing else to cancel: closes the panel if open.</summary>
    public bool CloseOnIdleEscape()
    {
        if (!ViewModel.IsOpen)
            return false;
        ViewModel.CloseCommand.Execute(null);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _cueTimer.Stop();
        _shell.RemoveHandler(InputElement.PointerPressedEvent, OnActivity);
        _shell.RemoveHandler(InputElement.PointerMovedEvent, OnActivity);
        _shell.RemoveHandler(InputElement.PointerWheelChangedEvent, OnActivity);
        _shell.RemoveHandler(InputElement.KeyDownEvent, OnActivity);
        if (_console != null)
            _console.EntryAdded -= OnLogged;
        if (_compact != null)
            _compact.PropertyChanged -= OnCompactChanged;
    }

    private void OnActivity(object? sender, RoutedEventArgs e) => ViewModel.Nudge.RecordActivity();

    private void OnLogged(object? sender, Log entry)
    {
        if (entry.Level >= LogLevel.Error)
            Dispatcher.UIThread.Post(ViewModel.Nudge.RecordError);
    }

    private void OnCompactChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CompactLayoutViewModel.IsCompact) && _compact != null)
            _button.ShowLabel = !_compact.IsCompact;
    }

    private void FocusButton() => _button.Button.Focus();
}
