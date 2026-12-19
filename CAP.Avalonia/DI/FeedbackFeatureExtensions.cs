using CAP_Core;
using CAP_Core.Feedback.Nudge;
using CAP_Core.Feedback.Relay;
using CAP_Core.Preferences;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Tools.Session;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Feedback;
using CAP.Avalonia.ViewModels.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>
/// Registers the in-app feedback panel, its reminder cue and settings page, and its delivery: the
/// relay when one is configured (<see cref="FeedbackRelayEndpoint"/>), otherwise a GitHub draft.
/// The app holds no GitHub credentials.
/// </summary>
public static class FeedbackFeatureExtensions
{
    /// <summary>Adds the feedback feature.</summary>
    public static IServiceCollection AddFeedbackFeature(this IServiceCollection services)
    {
        services.AddSingleton(_ => FeedbackEnvironment.Capture());
        services.AddSingleton(sp => new FeedbackDiagnosticsCollector(sp.GetService<ErrorConsoleService>(),
            sp.GetRequiredService<FeedbackEnvironment>(), () => sp.GetService<MainViewModel>()));
        services.AddSingleton(sp => new FeedbackScreenshotCapture(sp.GetService<CanvasSnapshotRenderer>(),
            () => sp.GetService<MainViewModel>()));
        services.AddSingleton(sp => new FeedbackDesignSnapshot(() => sp.GetService<MainViewModel>()));
        services.AddSingleton<FeedbackReportAssembler>();
        services.AddSingleton(sp => CreateDelivery(sp.GetRequiredService<IUrlLauncher>(),
            sp.GetRequiredService<FeedbackEnvironment>(), FeedbackRelayEndpoint.Resolve()));
        services.AddSingleton<IFeedbackPreferences>(sp => sp.GetRequiredService<UserPreferencesService>());
        services.AddSingleton(sp => new FeedbackNudgeViewModel(new FeedbackNudgePolicy(),
            sp.GetRequiredService<IFeedbackPreferences>().GetFeedbackNudgeEnabled()));
        services.AddSingleton<FeedbackViewModel>();
        services.AddSingleton(sp => new FeedbackShellParts(sp.GetRequiredService<FeedbackViewModel>(),
            sp.GetRequiredService<FeedbackScreenshotCapture>(), sp.GetService<ErrorConsoleService>()));
        services.AddTransient<FeedbackSettingsViewModel>();
        services.AddTransient<ISettingsPage, FeedbackSettingsPage>();
        return services;
    }

    /// <summary>The relay when <paramref name="relay"/> is set, always with the GitHub draft as fallback.</summary>
    public static FeedbackDelivery CreateDelivery(IUrlLauncher urls, FeedbackEnvironment environment, Uri? relay)
    {
        var draft = new GitHubFeedbackTransport(urls, offerDownloads: HostCapabilities.Current.IsBrowser);
        if (relay == null)
            return new FeedbackDelivery(draft);
        var client = new FeedbackRelayClient(new HttpClient(), relay, $"Lunima {environment.Version}");
        return new FeedbackDelivery(draft, client);
    }
}
