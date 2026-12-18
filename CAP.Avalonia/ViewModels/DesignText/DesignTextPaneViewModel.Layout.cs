using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Where the code pane is shown: docked beside the canvas, docked over the whole editor area
/// (full screen, canvas hidden) or moved into its own window. The view model stays the same in
/// every placement, so the editor, its text and the live sync are never duplicated.
/// </summary>
public partial class DesignTextPaneViewModel
{
    /// <summary>Pane width on first open and after a splitter drag collapsed the pane.</summary>
    public const double DefaultPaneWidth = 420;

    /// <summary>Dragging the splitter so the pane would be narrower than this closes the pane.</summary>
    public const double CollapseWidth = 200;

    /// <summary>True while the docked pane fills the editor area and the canvas is hidden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnterFullScreen))]
    private bool _isFullScreen;

    /// <summary>True while the pane lives in its own window.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocked), nameof(CanEnterFullScreen), nameof(CanOpenWindow))]
    private bool _isDetached;

    /// <summary>True when the host can open a separate window (the desktop app, not the web app).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenWindow))]
    private bool _canDetach;

    /// <summary>True when the pane is open beside (or, full screen, instead of) the canvas.</summary>
    public bool IsDocked => IsOpen && !IsDetached;

    /// <summary>True when "Full screen" is offered: the pane is docked and not full screen yet.</summary>
    public bool CanEnterFullScreen => IsDocked && !IsFullScreen;

    /// <summary>True when "Open in separate window" is offered.</summary>
    public bool CanOpenWindow => CanDetach && !IsDetached;

    /// <summary>Opens the pane docked beside the canvas (canvas edge button).</summary>
    [RelayCommand]
    private void Open() => IsOpen = true;

    /// <summary>Switches the docked pane between beside the canvas and full screen.</summary>
    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsDetached)
            return;
        IsOpen = true;
        IsFullScreen = !IsFullScreen;
    }

    /// <summary>Leaves full screen (Esc); returns false when the pane was not full screen.</summary>
    public bool ExitFullScreen()
    {
        if (!IsFullScreen)
            return false;
        IsFullScreen = false;
        return true;
    }

    /// <summary>Moves the pane into its own window, or docks it back beside the canvas.</summary>
    [RelayCommand]
    private void ToggleWindow()
    {
        if (!IsDetached && !CanDetach)
            return;
        IsFullScreen = false;
        IsOpen = true;
        IsDetached = !IsDetached;
    }

    /// <summary>The pane's window was closed: the pane docks back beside the canvas.</summary>
    public void DockBack() => IsDetached = false;

    /// <summary>
    /// A splitter drag left the pane too narrow: the pane closes and opens next time at the
    /// default width instead of the sliver it was dragged to.
    /// </summary>
    public void CollapseFromDrag()
    {
        PaneWidth = DefaultPaneWidth;
        IsOpen = false;
    }
}
