using CAP.Avalonia.ViewModels.Feedback;
using CAP.Avalonia.Views.Feedback;
using CAP.Avalonia.Views.Shell.Hosting;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>Hosts the focused feedback workflow using the shell's desktop or browser presenter.</summary>
public sealed class FeedbackDialogService(ShellDialogHost host)
{
    /// <summary>Shows the draft without interacting with the design.</summary>
    public async Task ShowAsync(FeedbackViewModel model)
    {
        var presenter = host.Resolve();
        if (presenter == null) return;
        var view = new FeedbackDialog { DataContext = model };
        void Close() => ShellDialogs.Close(view);
        model.CloseRequested += Close;
        try
        {
            await presenter.ShowModalAsync(new ShellDialogRequest(
                LocalizationService.Instance.Translate("Feedback.Title"), view)
            { Width = 600, Height = 620, CanResize = true, InitialFocus = view.InitialInput });
        }
        finally { model.CloseRequested -= Close; }
    }
}
