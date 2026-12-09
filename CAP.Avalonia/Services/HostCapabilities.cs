namespace CAP.Avalonia.Services;

/// <summary>
/// What the running host offers beyond the shared editor. The desktop app launches external tools
/// (Python/Nazca, Docker, KLayout, Claude Code) and updates itself; the browser app runs the editor
/// and the circuit simulation only. Features ask this instead of probing the platform themselves,
/// so tests can exercise the browser path on a desktop runner.
/// </summary>
public sealed class HostCapabilities
{
    /// <summary>The installed desktop application (Windows, macOS, Linux).</summary>
    public static HostCapabilities Desktop { get; } = new(isBrowser: false);

    /// <summary>The WebAssembly web app.</summary>
    public static HostCapabilities Browser { get; } = new(isBrowser: true);

    /// <summary>The host this process runs in.</summary>
    public static HostCapabilities Current { get; } = OperatingSystem.IsBrowser() ? Browser : Desktop;

    private HostCapabilities(bool isBrowser) => IsBrowser = isBrowser;

    /// <summary>True in the WebAssembly web app.</summary>
    public bool IsBrowser { get; }

    /// <summary>External processes (Python/Nazca, Docker, KLayout, Claude Code) can be started.</summary>
    public bool CanLaunchProcesses => !IsBrowser;

    /// <summary>The app can check for, download and install its own updates.</summary>
    public bool CanSelfUpdate => !IsBrowser;
}
