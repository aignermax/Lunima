using CAP.Avalonia.Services.DesktopIntegration;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP_Core.Export;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopIntegration.Registration;

/// <summary>
/// Registration against a real Linux desktop toolchain (<c>xdg-mime</c>, MIME and desktop
/// databases), confined to temporary XDG folders: afterwards the desktop resolves
/// <c>lunima://</c> and <c>.lun</c> to this copy, and an existing copy is never replaced.
/// </summary>
public class LinuxShellRegistrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"xdg-{Guid.NewGuid():N}");
    private readonly string _dataHome;
    private readonly string _configHome;
    private readonly string _ownExecutable;
    private readonly ProcessLaunchFactory _launch = ProcessLaunchFactory.CreateDefault();

    /// <summary>Generic desktop, so xdg-mime reads and writes the plain mimeapps.list in the temp folders.</summary>
    private static readonly Dictionary<string, string> GenericDesktop = new()
    {
        ["XDG_CURRENT_DESKTOP"] = "X-Generic",
        ["DE"] = "generic",
        ["XDG_DATA_DIRS"] = "/usr/share",
    };

    public LinuxShellRegistrationTests()
    {
        _dataHome = Path.Combine(_root, "data");
        _configHome = Path.Combine(_root, "config");
        _ownExecutable = Path.Combine(_root, "Lunima 1", "Lunima");
        Directory.CreateDirectory(Path.GetDirectoryName(_ownExecutable)!);
        File.WriteAllText(_ownExecutable, "");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private LinuxShellRegistration For(string executable) =>
        new(executable, _dataHome, _configHome, () => [1, 2, 3], _launch, GenericDesktop);

    private static bool DesktopToolsAvailable() =>
        OperatingSystem.IsLinux() && (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Any(folder => File.Exists(Path.Combine(folder, "xdg-mime")));

    [Fact]
    public async Task Register_MakesTheDesktopOpenLinksAndDesignsWithThisCopy()
    {
        if (!DesktopToolsAvailable())
            return;
        var registration = For(_ownExecutable);
        (await registration.QueryAsync()).State.ShouldBe(ShellRegistrationState.NotRegistered);

        var status = await registration.RegisterAsync();

        status.State.ShouldBe(ShellRegistrationState.ThisCopy);
        (await QueryDefaultAsync(LinuxDesktopEntry.SchemeMimeType)).ShouldBe(LinuxDesktopEntry.FileName);
        (await QueryDefaultAsync(LinuxDesktopEntry.DesignMimeType)).ShouldBe(LinuxDesktopEntry.FileName);
        (await registration.QueryAsync()).State.ShouldBe(ShellRegistrationState.ThisCopy);
        File.Exists(Path.Combine(_dataHome, "icons", "lunima.png")).ShouldBeTrue();
    }

    [Fact]
    public async Task AnotherExistingCopy_IsNotReplacedAutomatically_ButCanBeOnRequest()
    {
        if (!DesktopToolsAvailable())
            return;
        await For(_ownExecutable).RegisterAsync();
        var second = Path.Combine(_root, "Lunima 2", "Lunima");
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        File.WriteAllText(second, "");

        var automatic = await For(second).RegisterIfUnclaimedAsync();

        automatic.State.ShouldBe(ShellRegistrationState.OtherCopy);
        automatic.Handler.ShouldBe(_ownExecutable);
        (await For(second).RegisterAsync()).State.ShouldBe(ShellRegistrationState.ThisCopy);
        (await For(_ownExecutable).QueryAsync()).State.ShouldBe(ShellRegistrationState.OtherCopy);
    }

    [Fact]
    public async Task CopyThatWasDeleted_IsReplacedAutomatically()
    {
        if (!DesktopToolsAvailable())
            return;
        var gone = Path.Combine(_root, "gone", "Lunima");
        await For(gone).RegisterAsync();

        var status = await For(_ownExecutable).RegisterIfUnclaimedAsync();

        status.State.ShouldBe(ShellRegistrationState.ThisCopy);
        HandlerCommand.ExecutableOfDesktopEntry(File.ReadAllText(Path.Combine(_dataHome, "applications", LinuxDesktopEntry.FileName)))
            .ShouldBe(_ownExecutable);
    }

    [Fact]
    public async Task DefaultNamingARemovedPackage_DoesNotBlockRegistration()
    {
        if (!DesktopToolsAvailable())
            return;
        Directory.CreateDirectory(_configHome);
        File.WriteAllText(Path.Combine(_configHome, "mimeapps.list"),
            "[Default Applications]\nx-scheme-handler/lunima=removed-lunima.desktop\n");

        (await For(_ownExecutable).QueryAsync()).State.ShouldBe(ShellRegistrationState.NotRegistered);
        (await For(_ownExecutable).RegisterIfUnclaimedAsync()).State.ShouldBe(ShellRegistrationState.ThisCopy);
    }

    [Fact]
    public async Task OwnEntry_ButLinksSentElsewhere_IsAnotherCopy()
    {
        if (!DesktopToolsAvailable())
            return;
        await For(_ownExecutable).RegisterAsync();
        File.WriteAllText(Path.Combine(_dataHome, "applications", "other.desktop"),
            "[Desktop Entry]\nType=Application\nName=Other\nExec=/bin/true %u\nMimeType=x-scheme-handler/lunima;\n");
        File.WriteAllText(Path.Combine(_configHome, "mimeapps.list"), "[Default Applications]\nx-scheme-handler/lunima=other.desktop\n");

        var status = await For(_ownExecutable).QueryAsync();

        status.State.ShouldBe(ShellRegistrationState.OtherCopy);
        status.Handler.ShouldBe("other.desktop");
    }

    [Fact]
    public async Task PathWithLineBreak_IsRefused_WithAReason()
    {
        if (!OperatingSystem.IsLinux())
            return;

        var status = await For("/tmp/evil\nExec=/bin/sh/Lunima").RegisterAsync();

        status.State.ShouldBe(ShellRegistrationState.NotRegistered);
        status.Problem.ShouldNotBeNull();
        File.Exists(Path.Combine(_dataHome, "applications", LinuxDesktopEntry.FileName)).ShouldBeFalse();
    }

    [Fact]
    public async Task DefaultThatCannotBeChanged_IsReported_NotFatal()
    {
        if (!DesktopToolsAvailable() || Environment.UserName == "root")
            return;
        var applications = Path.Combine(_dataHome, "applications");
        Directory.CreateDirectory(applications);
        File.WriteAllText(Path.Combine(applications, "other.desktop"),
            "[Desktop Entry]\nType=Application\nName=Other\nExec=/bin/true %u\nMimeType=x-scheme-handler/lunima;\n");
        Directory.CreateDirectory(_configHome);
        var mimeApps = Path.Combine(_configHome, "mimeapps.list");
        File.WriteAllText(mimeApps, "[Default Applications]\nx-scheme-handler/lunima=other.desktop\n");
        File.SetUnixFileMode(mimeApps, UnixFileMode.UserRead);
        File.SetUnixFileMode(_configHome, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var status = await For(_ownExecutable).RegisterAsync();

            status.State.ShouldBe(ShellRegistrationState.ThisCopy, "the entry is written; only the default could not be set");
            status.Problem.ShouldNotBeNull().ShouldContain("other.desktop");
        }
        finally
        {
            File.SetUnixFileMode(_configHome, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private async Task<string> QueryDefaultAsync(string mimeType)
    {
        var environment = new Dictionary<string, string>(GenericDesktop) { ["XDG_DATA_HOME"] = _dataHome, ["XDG_CONFIG_HOME"] = _configHome };
        _launch.TryBuild("xdg-mime", ["query", "default", mimeType], null, environment, out var startInfo, out _).ShouldBeTrue();
        var result = await CAP.Avalonia.Services.AgentBridge.Registration.CliProcessRunner.RunAsync(startInfo, TimeSpan.FromSeconds(10), CancellationToken.None);
        return result.Output.Trim();
    }
}
