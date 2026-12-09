using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP_Core.Export;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>Picks how this copy registers for links and files on the current system.</summary>
public static class ShellRegistrationFactory
{
    private const string DotnetHost = "dotnet";

    /// <summary>
    /// The registration for <paramref name="executable"/> (normally <see cref="Environment.ProcessPath"/>).
    /// macOS reads it from the app bundle; the web app and <c>dotnet run</c> have nothing to register.
    /// </summary>
    public static IShellRegistration ForCurrentPlatform(string? executable, Func<byte[]?> iconPng, ProcessLaunchFactory launch)
    {
        if (OperatingSystem.IsBrowser() || executable == null
            || Path.GetFileNameWithoutExtension(executable).Equals(DotnetHost, StringComparison.OrdinalIgnoreCase))
            return new FixedShellRegistration(ShellRegistrationState.Unsupported);
        if (OperatingSystem.IsMacOS())
            return new FixedShellRegistration(ShellRegistrationState.ManagedBySystem);
        if (OperatingSystem.IsWindows())
            return new WindowsShellRegistration(executable);
        return new LinuxShellRegistration(executable, CAP_Core.Helpers.AppDataFolders.LocalApplicationData,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), iconPng, launch);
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
