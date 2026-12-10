using System;
using System.Linq;
using Avalonia.Controls;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Settings.AgentBridge;

namespace CAP.Avalonia.Views.Settings;

/// <summary>
/// Settings content: a sidebar of the registered settings pages and the selected page. Hosted by
/// the desktop <see cref="SettingsWindow"/> and, in the web app, by an in-page frame.
/// </summary>
public partial class SettingsView : UserControl
{
    /// <summary>Creates the view; set <see cref="SettingsWindowViewModel"/> as its data context.</summary>
    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => WireClipboard();
    }

    /// <summary>Disposes the pages that hold resources once their host closes.</summary>
    public static void DisposePages(SettingsWindowViewModel vm)
    {
        foreach (var page in vm.Pages.OfType<IDisposable>())
            page.Dispose();
    }

    private void WireClipboard()
    {
        if (DataContext is not SettingsWindowViewModel vm)
            return;
        foreach (var agentBridge in vm.Pages.Select(p => p.ViewModel).OfType<AgentBridgeSettingsViewModel>())
        {
            agentBridge.CopyToClipboard = async text =>
            {
                if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(text);
            };
        }
    }

    private void OnManageInterpretersClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is SettingsWindowViewModel vm)
            vm.SelectPage(typeof(PythonEnvironmentsSettingsPage));
    }
}
