using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Sharing;
using CAP.Avalonia.ViewModels.Shell.DesktopOnly;
using CAP.Avalonia.Views.Sharing;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Views.Shell.DesktopOnly;

/// <summary>
/// Shows the "only in the desktop app" prompt for a feature the host cannot run (the web app has
/// no windows and launches no tools). Where the design can be handed to an installed Lunima Desktop,
/// that is the primary action; otherwise it offers the download of Lunima and of the current design.
/// </summary>
internal sealed class DesktopOnlyGate(IShellDialogPresenter presenter, IUrlLauncher urls, Func<Task>? downloadDesign,
    OpenInDesktopViewModel? handoff = null)
{
    private const double PromptWidth = 520;

    /// <summary>Shows the prompt for the feature named by <paramref name="featureKey"/>; completes when closed.</summary>
    public async Task ShowAsync(string featureKey)
    {
        var localization = LocalizationService.Instance;
        var view = new DesktopOnlyFeatureView();
        var canHandOver = handoff is { IsAvailable: true };
        var model = new DesktopOnlyFeatureViewModel(localization.Translate(featureKey).TrimEnd('…', '.'), urls, downloadDesign,
            canHandOver ? () => HandOver(view) : null);
        view.DataContext = model;
        Action close = () => ShellDialogs.Close(view);
        model.CloseRequested += close;
        if (handoff != null)
            handoff.CloseRequested += close;
        try
        {
            await presenter.ShowModalAsync(new ShellDialogRequest(localization.Translate("DesktopOnly.Title"), view)
            {
                Width = PromptWidth,
                InitialFocus = view.DefaultButton,
            });
        }
        finally
        {
            if (handoff != null)
                handoff.CloseRequested -= close;
        }
    }

    /// <summary>Shows the handoff states in the prompt and launches within the same click.</summary>
    private void HandOver(DesktopOnlyFeatureView view)
    {
        view.ShowHandoff(new OpenInDesktopCard { DataContext = handoff });
        handoff!.OpenCommand.Execute(null);
    }

    /// <summary>Shows the prompt without waiting for it.</summary>
    public void Show(string featureKey) => _ = ShowAsync(featureKey);
}
