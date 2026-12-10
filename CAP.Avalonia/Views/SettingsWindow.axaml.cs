using System;
using Avalonia.Controls;
using CAP.Avalonia.ViewModels.Settings;

namespace CAP.Avalonia.Views;

/// <summary>
/// Desktop window around <see cref="Settings.SettingsView"/>: a sidebar of registered settings
/// pages and the selected page's content.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Creates the window; set <see cref="SettingsWindowViewModel"/> as its data context.</summary>
    public SettingsWindow()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (DataContext is SettingsWindowViewModel vm)
            Settings.SettingsView.DisposePages(vm);
    }
}
