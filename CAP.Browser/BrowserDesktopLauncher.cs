using CAP.Avalonia.Services.DesktopHandoff;

namespace CAP.Browser;

/// <summary>Hands <c>lunima://</c> links to the system through the page (<c>wwwroot/lunima-host.js</c>).</summary>
internal sealed class BrowserDesktopLauncher : IDesktopLauncher
{
    private static readonly IReadOnlyDictionary<string, DesktopLaunchOutcome> Outcomes = new Dictionary<string, DesktopLaunchOutcome>
    {
        ["opened"] = DesktopLaunchOutcome.Opened,
        ["not-detected"] = DesktopLaunchOutcome.NotDetected,
        ["clipboard-failed"] = DesktopLaunchOutcome.ClipboardFailed,
    };

    /// <inheritdoc />
    public ClientPlatform Platform { get; } = BrowserInterop.ClientPlatform() switch
    {
        "windows" => ClientPlatform.Windows,
        "macos" => ClientPlatform.MacOS,
        "linux" => ClientPlatform.Linux,
        _ => ClientPlatform.Other,
    };

    /// <inheritdoc />
    public void Launch(DesktopLaunch launch, Action<DesktopLaunchOutcome> onOutcome) =>
        BrowserInterop.LaunchExternal(launch.Url, launch.ClipboardText, outcome =>
        {
            if (Outcomes.TryGetValue(outcome, out var known))
                onOutcome(known);
        });
}
