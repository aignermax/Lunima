using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Settings.AgentBridge;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Browser;

/// <summary>
/// The web app's replacements for desktop services: links, files and downloads. Settings pages
/// for local tools (Python, Docker, updates, the agent bridge) are dropped.
/// </summary>
internal static class BrowserHostServices
{
    private static readonly Type[] DesktopOnlySettingsPages =
    [
        typeof(UpdateSettingsPage), typeof(GdsExportSettingsPage), typeof(PythonEnvironmentsSettingsPage),
        typeof(AiAssistantSettingsPage), typeof(AgentBridgeSettingsPage), typeof(Tidy3dSettingsPage),
    ];

    /// <summary>Registers the browser services after the shared ones, so they take precedence.</summary>
    public static void AddBrowserHost(this IServiceCollection services)
    {
        services.AddSingleton<BrowserDownloads>();
        services.AddSingleton<IUrlLauncher, BrowserUrlLauncher>();
        services.AddSingleton<IFileDialogService>(sp => new BrowserFileBridge(MainTopLevel,
            sp.GetRequiredService<IInputDialogService>(), sp.GetRequiredService<BrowserDownloads>()));
        foreach (var page in services.Where(IsDesktopOnlySettingsPage).ToList())
            services.Remove(page);
    }

    private static bool IsDesktopOnlySettingsPage(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(ISettingsPage) && DesktopOnlySettingsPages.Contains(descriptor.ImplementationType);

    private static TopLevel? MainTopLevel() =>
        Application.Current?.ApplicationLifetime is ISingleViewApplicationLifetime { MainView: { } view }
            ? TopLevel.GetTopLevel(view)
            : null;
}
