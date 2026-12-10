using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.Views.Settings;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Views.Shell.DesktopOnly;

/// <summary>
/// Installs the shell callbacks a host without windows (the web app) can honour: everything that
/// would open a separate window shows the desktop-only prompt instead; settings and renaming open
/// in-page. The desktop counterpart is <c>MainShellView.WireWindowFeatures</c>.
/// </summary>
internal static class WindowlessShellWiring
{
    private const double SettingsWidth = 820;
    private const double SettingsHeight = 680;

    /// <summary>Binds the callbacks; <paramref name="bindings"/> restores the previous ones on dispose.</summary>
    public static void Wire(MainViewModel vm, CallbackBindings bindings, DesktopOnlyGate gate, IInputDialogService input,
        IShellDialogPresenter dialogs, Func<SettingsWindowViewModel?> settings)
    {
        bindings.Bind(() => vm.ShowSettingsWindowAsync, value => vm.ShowSettingsWindowAsync = value,
            page => ShowSettingsAsync(dialogs, gate, settings, page));
        bindings.Bind(() => vm.LeftPanel.ShowNewComponentWindowAsync, value => vm.LeftPanel.ShowNewComponentWindowAsync = value,
            _ => gate.ShowAsync(DesktopOnlyFeatures.ComponentEditor));
        bindings.Bind(() => vm.LeftPanel.ShowImportWizardAsync, value => vm.LeftPanel.ShowImportWizardAsync = value,
            async _ => { await gate.ShowAsync(DesktopOnlyFeatures.PdkImport); return null; });
        bindings.Bind(() => vm.LeftPanel.ComponentLibrary.ShowRenameDialogAsync, value => vm.LeftPanel.ComponentLibrary.ShowRenameDialogAsync = value,
            name => input.ShowInputDialogAsync(Translate("Rename.Title"), Translate("Rename.EnterNewName"), name));
        bindings.Bind(() => vm.GdsImport.ShowImportDialogAsync, value => vm.GdsImport.ShowImportDialogAsync = value,
            _ => gate.ShowAsync(DesktopOnlyFeatures.GdsImport));
        bindings.Bind(() => vm.ShowPdkOffsetEditorRequested, value => vm.ShowPdkOffsetEditorRequested = value,
            () => gate.Show(DesktopOnlyFeatures.PdkEditor));
        bindings.Bind(() => vm.RightPanel.OnaAnalysis.OpenWindowAsync, value => vm.RightPanel.OnaAnalysis.OpenWindowAsync = value,
            _ => gate.ShowAsync(DesktopOnlyFeatures.OnaAnalyzer));
        bindings.Bind(() => vm.LeftPanel.HierarchyPanel.OpenComponentSettings, value => vm.LeftPanel.HierarchyPanel.OpenComponentSettings = value,
            _ => gate.Show(DesktopOnlyFeatures.ComponentEditor));
        bindings.Bind(() => vm.CanvasInteraction.OpenComponentSettings, value => vm.CanvasInteraction.OpenComponentSettings = value,
            _ => gate.Show(DesktopOnlyFeatures.ComponentEditor));
        WireExports(vm, bindings, gate);
    }

    private static void WireExports(MainViewModel vm, CallbackBindings bindings, DesktopOnlyGate gate)
    {
        bindings.Bind(() => vm.PhotonTorchExportFormat.ShowOptionsDialogAsync, value => vm.PhotonTorchExportFormat.ShowOptionsDialogAsync = value,
            () => gate.ShowAsync(DesktopOnlyFeatures.Export));
        bindings.Bind(() => vm.VerilogAExportFormat.ShowOptionsDialogAsync, value => vm.VerilogAExportFormat.ShowOptionsDialogAsync = value,
            () => gate.ShowAsync(DesktopOnlyFeatures.Export));
        bindings.Bind(() => vm.GdsFactoryExportFormat.ShowOptionsDialogAsync, value => vm.GdsFactoryExportFormat.ShowOptionsDialogAsync = value,
            () => gate.ShowAsync(DesktopOnlyFeatures.Export));
    }

    /// <summary>
    /// Shows the host's settings pages in-page. A request for a page the host does not offer (the
    /// Python environments, for one) gets the desktop-only prompt instead.
    /// </summary>
    private static async Task ShowSettingsAsync(IShellDialogPresenter dialogs, DesktopOnlyGate gate,
        Func<SettingsWindowViewModel?> settings, Type? pageType)
    {
        if (settings() is not { } model)
        {
            await gate.ShowAsync(DesktopOnlyFeatures.Settings);
            return;
        }
        try
        {
            if (pageType != null && model.Pages.All(page => page.GetType() != pageType))
            {
                await gate.ShowAsync(DesktopOnlyFeatures.Settings);
                return;
            }
            if (pageType != null)
                model.SelectPage(pageType);
            await dialogs.ShowModalAsync(new ShellDialogRequest(Translate("Settings.WindowTitle"),
                new SettingsView { DataContext = model }) { Width = SettingsWidth, Height = SettingsHeight, CanResize = true });
        }
        finally
        {
            SettingsView.DisposePages(model);
        }
    }

    private static string Translate(string key) => Services.Localization.LocalizationService.Instance.Translate(key);
}
