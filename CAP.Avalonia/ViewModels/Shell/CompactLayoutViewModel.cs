using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Shell;

/// <summary>
/// Layout of the editor on phones and tablets. On a narrow or low viewport (a phone in landscape)
/// the side panels collapse so the canvas gets the space; toolbar toggles bring one of them back at
/// a time. Once a finger has touched the app the toolbar uses touch-sized targets. A desktop window
/// only switches when touch input was seen, so mouse users keep the familiar layout at any size.
/// </summary>
public partial class CompactLayoutViewModel : ObservableObject
{
    /// <summary>Viewports narrower than this (DIP) get the compact layout.</summary>
    public const double CompactMaxWidth = 1024;

    /// <summary>Viewports lower than this (DIP) get the compact layout (phone in landscape).</summary>
    public const double CompactMaxHeight = 600;

    /// <summary>Toolbar button size (DIP) once touch is used: a comfortable fingertip target.</summary>
    public const double TouchToolbarButtonSize = 40;

    private readonly bool _isBrowserHost;
    private bool _touchSeen;
    private Size _viewport;

    /// <summary>Creates the layout state.</summary>
    /// <param name="isBrowserHost">The web app collapses on narrow viewports even before the first touch.</param>
    public CompactLayoutViewModel(bool isBrowserHost) => _isBrowserHost = isBrowserHost;

    /// <summary>The side panels are collapsed and opened on demand.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLibraryPanel), nameof(ShowPropertiesPanel))]
    private bool _isCompact;

    /// <summary>Touch is in use: toolbar targets grow to <see cref="TouchToolbarButtonSize"/>.</summary>
    [ObservableProperty]
    private bool _isTouchMode;

    /// <summary>In the compact layout: the library pane is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLibraryPanel))]
    private bool _isLibraryOpen;

    /// <summary>In the compact layout: the properties pane is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPropertiesPanel))]
    private bool _isPropertiesOpen;

    /// <summary>The left library pane is shown.</summary>
    public bool ShowLibraryPanel => !IsCompact || IsLibraryOpen;

    /// <summary>The right properties pane is shown.</summary>
    public bool ShowPropertiesPanel => !IsCompact || IsPropertiesOpen;

    /// <summary>True when a viewport of this size counts as a phone/small-tablet viewport.</summary>
    public static bool IsNarrow(Size viewport) =>
        viewport.Width > 0 && (viewport.Width < CompactMaxWidth || viewport.Height < CompactMaxHeight);

    /// <summary>The editor surface was resized.</summary>
    public void UpdateViewport(Size viewport)
    {
        _viewport = viewport;
        Recompute();
    }

    /// <summary>A finger touched the app: switch to touch-sized targets (and allow the compact layout).</summary>
    public void NoteTouchInput()
    {
        if (_touchSeen) return;
        _touchSeen = true;
        Recompute();
    }

    /// <summary>A library template was picked: in the compact layout give the canvas back for placing it.</summary>
    public void CloseLibraryAfterPick()
    {
        if (IsCompact) IsLibraryOpen = false;
    }

    /// <summary>Opens or closes the library pane; only one pane is open at a time in the compact layout.</summary>
    [RelayCommand]
    private void ToggleLibrary()
    {
        IsLibraryOpen = !IsLibraryOpen;
        if (IsLibraryOpen) IsPropertiesOpen = false;
    }

    /// <summary>Opens or closes the properties pane; only one pane is open at a time in the compact layout.</summary>
    [RelayCommand]
    private void ToggleProperties()
    {
        IsPropertiesOpen = !IsPropertiesOpen;
        if (IsPropertiesOpen) IsLibraryOpen = false;
    }

    private void Recompute()
    {
        IsCompact = (_isBrowserHost || _touchSeen) && IsNarrow(_viewport);
        IsTouchMode = _touchSeen || IsCompact;
    }
}
