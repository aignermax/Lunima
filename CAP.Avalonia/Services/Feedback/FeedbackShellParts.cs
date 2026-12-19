using CAP_Core;
using CAP_Core.Feedback.Nudge;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>What the editor shell needs to host the feedback panel.</summary>
/// <param name="ViewModel">The session's feedback panel model.</param>
/// <param name="Screenshot">The screenshot source the shell attaches itself to.</param>
/// <param name="Console">Error console whose errors briefly light the button's cue; null to use the editor's.</param>
public sealed record FeedbackShellParts(FeedbackViewModel ViewModel, FeedbackScreenshotCapture Screenshot, ErrorConsoleService? Console)
{
    /// <summary>
    /// Feedback for a shell built without the app container (designer, UI tests): GitHub-draft
    /// delivery, reminder on, reading the design from <paramref name="main"/>.
    /// </summary>
    public static FeedbackShellParts CreateStandalone(IUrlLauncher urls, Func<MainViewModel?> main, ErrorConsoleService? console)
    {
        var environment = FeedbackEnvironment.Capture();
        var screenshot = new FeedbackScreenshotCapture(null, main);
        var assembler = new FeedbackReportAssembler(new FeedbackDiagnosticsCollector(console, environment, main),
            screenshot, new FeedbackDesignSnapshot(main));
        var model = new FeedbackViewModel(assembler, new FeedbackDelivery(new GitHubFeedbackTransport(urls, offerDownloads: HostCapabilities.Current.IsBrowser)),
            new FeedbackNudgeViewModel(new FeedbackNudgePolicy()), urls);
        return new FeedbackShellParts(model, screenshot, console);
    }
}
