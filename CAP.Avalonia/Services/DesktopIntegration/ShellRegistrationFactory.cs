using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP_Core.Export;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>Picks how this copy registers for links and files on the current system.</summary>
public static class ShellRegistrationFactory
{
    private const string DotnetHost = "dotnet";
    private const string MacBundleMarker = ".app/Contents/MacOS/";
    private static readonly string[] BuildOutputMarkers = ["/bin/Debug/", "/bin/Release/"];

    /// <summary>
    /// The registration for <paramref name="executable"/> (normally <see cref="Environment.ProcessPath"/>).
    /// macOS reads it from the app bundle. The web app, <c>dotnet run</c>, build outputs and copies
    /// in the temp folder (test sandboxes) register nothing: they would claim links for a copy that
    /// soon disappears.
    /// </summary>
    public static IShellRegistration ForCurrentPlatform(string? executable, Func<byte[]?> iconPng, ProcessLaunchFactory launch)
    {
        if (OperatingSystem.IsBrowser() || executable == null || IsTransient(executable))
            return new FixedShellRegistration(ShellRegistrationState.Unsupported);
        if (OperatingSystem.IsMacOS())
            return new FixedShellRegistration(executable.Contains(MacBundleMarker, StringComparison.Ordinal)
                ? ShellRegistrationState.ManagedBySystem
                : ShellRegistrationState.Unsupported);
        if (OperatingSystem.IsWindows())
            return new WindowsShellRegistration(executable);
        return new LinuxShellRegistration(executable, CAP_Core.Helpers.AppDataFolders.LocalApplicationData,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), iconPng, launch);
    }

    /// <summary>Whether <paramref name="executable"/> is a development or throw-away copy.</summary>
    public static bool IsTransient(string executable)
    {
        var path = executable.Replace('\\', '/');
        var temp = Path.GetTempPath().Replace('\\', '/');
        return Path.GetFileNameWithoutExtension(executable).Equals(DotnetHost, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(temp, StringComparison.OrdinalIgnoreCase)
            || BuildOutputMarkers.Any(marker => path.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A system where this copy registers nothing itself.</summary>
    private sealed class FixedShellRegistration(ShellRegistrationState state) : IShellRegistration
    {
        public Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ShellRegistrationStatus(state));

        public Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ShellRegistrationStatus(state));
    }
}
