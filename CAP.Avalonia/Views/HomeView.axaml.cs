using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CAP.Avalonia.Behaviors;
using CAP.Avalonia.ViewModels.Home;

namespace CAP.Avalonia.Views;

/// <summary>
/// Home screen UserControl shown as the main window's startup state
/// (recent projects, new/open project). All behavior lives in
/// <see cref="ViewModels.Home.HomeViewModel"/>; the view only turns a tap on the
/// dimmed editor around the card into <see cref="HomeViewModel.Dismiss"/>.
/// </summary>
public partial class HomeView : UserControl
{
    private bool _pressBelongsToPopup;

    /// <summary>Creates the view and listens for taps outside the card.</summary>
    public HomeView()
    {
        InitializeComponent();
        OpenLightDismissPopups.EnsureTracking();
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(global::Avalonia.Input.Gestures.TappedEvent, OnTapped);
    }

    // A press that light-dismisses a menu or flyout only closes that popup; Home stays.
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e) =>
        _pressBelongsToPopup = e.Handled || OpenLightDismissPopups.AnyOpenOver(this);

    // Tapped rather than PointerPressed: a touch drag that scrolls an oversized card must not close it.
    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (_pressBelongsToPopup)
            return;
        if (e.Source is global::Avalonia.Visual source && (source == HomeCard || HomeCard.IsVisualAncestorOf(source)))
            return;
        if (DataContext is not HomeViewModel home)
            return;
        home.Dismiss();
        e.Handled = true;
    }
}
