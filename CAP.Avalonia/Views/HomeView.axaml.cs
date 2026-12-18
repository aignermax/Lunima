using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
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
    /// <summary>Creates the view and listens for taps outside the card.</summary>
    public HomeView()
    {
        InitializeComponent();
        AddHandler(global::Avalonia.Input.Gestures.TappedEvent, OnTapped);
    }

    // Tapped rather than PointerPressed: a touch drag that scrolls an oversized card must not close it.
    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is global::Avalonia.Visual source && (source == HomeCard || HomeCard.IsVisualAncestorOf(source)))
            return;
        if (DataContext is not HomeViewModel home)
            return;
        home.Dismiss();
        e.Handled = true;
    }
}
