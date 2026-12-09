using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Shell.DesktopOnly;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Views.Shell.DesktopOnly;

/// <summary>
/// Shows the "only in the desktop app" prompt for a feature the host cannot run (the web app has
/// no windows and launches no tools), offering the download of Lunima and of the current design.
/// </summary>
internal sealed class DesktopOnlyGate(IShellDialogPresenter presenter, IUrlLauncher urls, Func<Task>? downloadDesign)
{
    private const double PromptWidth = 520;

    /// <summary>Shows the prompt for the feature named by <paramref name="featureKey"/>; completes when closed.</summary>
    public Task ShowAsync(string featureKey)
    {
        var localization = LocalizationService.Instance;
        var model = new DesktopOnlyFeatureViewModel(localization.Translate(featureKey).TrimEnd('…', '.'), urls, downloadDesign);
        var view = new DesktopOnlyFeatureView { DataContext = model };
        model.CloseRequested += () => ShellDialogs.Close(view);
        return presenter.ShowModalAsync(new ShellDialogRequest(localization.Translate("DesktopOnly.Title"), view)
        {
            Width = PromptWidth,
            InitialFocus = view.DefaultButton,
        });
    }

    /// <summary>Shows the prompt without waiting for it.</summary>
    public void Show(string featureKey) => _ = ShowAsync(featureKey);
}
