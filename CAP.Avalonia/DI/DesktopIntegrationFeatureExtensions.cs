using Avalonia.Platform;
using CAP.Avalonia.Services.DesktopIntegration;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Settings.DesktopIntegration;
using CAP_Core.Export;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>
/// Registers how this copy becomes the app for <c>lunima://</c> links and <c>.lun</c> files, and the
/// "Links and files" settings page (docs/DESKTOP-HANDOFF.md).
/// </summary>
public static class DesktopIntegrationFeatureExtensions
{
    private static readonly Uri IconUri = new("avares://CAP.Avalonia/Assets/LunimaIcon.png");

    /// <summary>Adds the shell registration for the current system and its settings page.</summary>
    public static IServiceCollection AddDesktopIntegrationFeature(this IServiceCollection services)
    {
        services.AddSingleton<IShellRegistration>(provider => ShellRegistrationFactory.ForCurrentPlatform(
            Environment.ProcessPath, ReadIcon, provider.GetRequiredService<ProcessLaunchFactory>()));
        services.AddTransient<DesktopIntegrationSettingsViewModel>();
        services.AddTransient<ISettingsPage, DesktopIntegrationSettingsPage>();
        return services;
    }

    private static byte[]? ReadIcon()
    {
        if (!AssetLoader.Exists(IconUri))
            return null;
        using var stream = AssetLoader.Open(IconUri);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
