using CAP.Avalonia.Services.AgentBridge.Registration;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP_Core.Export;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>
/// Registers a copy of Lunima with the Linux desktop for the current user: an application entry in
/// <c>$XDG_DATA_HOME/applications</c>, a MIME type for <c>.lun</c>, and the default handler for
/// <c>lunima://</c> links and <c>.lun</c> files through <c>xdg-mime</c>, which browsers consult.
/// </summary>
public sealed class LinuxShellRegistration : IShellRegistration
{
    private const string IconFileName = "lunima.png";
    private const string DefaultDataDirs = "/usr/local/share:/usr/share";
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(10);

    private readonly string _executable;
    private readonly string _dataHome;
    private readonly Func<byte[]?> _iconPng;
    private readonly ProcessLaunchFactory _launch;
    private readonly IReadOnlyDictionary<string, string> _toolEnvironment;

    /// <summary>Registers <paramref name="executable"/> below the given XDG folders.</summary>
    /// <param name="executable">The program links and files should start.</param>
    /// <param name="dataHome">The user's <c>XDG_DATA_HOME</c>.</param>
    /// <param name="configHome">The user's <c>XDG_CONFIG_HOME</c> (where <c>mimeapps.list</c> lives).</param>
    /// <param name="iconPng">Reads the app icon to show for links and files (PNG), if there is one.</param>
    /// <param name="launch">Builds the <c>xdg-mime</c> and database tool processes.</param>
    /// <param name="toolEnvironment">Further variables for those tools (tests pin the desktop type).</param>
    public LinuxShellRegistration(string executable, string dataHome, string configHome, Func<byte[]?> iconPng,
        ProcessLaunchFactory launch, IReadOnlyDictionary<string, string>? toolEnvironment = null)
    {
        _executable = executable;
        _dataHome = dataHome;
        _iconPng = iconPng;
        _launch = launch;
        var environment = new Dictionary<string, string>(toolEnvironment ?? new Dictionary<string, string>())
        {
            ["XDG_DATA_HOME"] = dataHome,
            ["XDG_CONFIG_HOME"] = configHome,
        };
        _toolEnvironment = environment;
    }

    private string ApplicationsFolder => Path.Combine(_dataHome, "applications");

    private string EntryPath => Path.Combine(ApplicationsFolder, LinuxDesktopEntry.FileName);

    /// <inheritdoc/>
    public async Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default)
    {
        var defaultId = await DefaultHandlerAsync(cancellationToken);
        var foreignDefault = defaultId.Length > 0 && defaultId != LinuxDesktopEntry.FileName && DesktopEntryExists(defaultId);
        if (await ReadOwnEntryAsync(cancellationToken) is not { } entry)
        {
            // Without our own entry, a default that still exists is another installation (a package, say).
            return foreignDefault
                ? new ShellRegistrationStatus(ShellRegistrationState.OtherCopy, defaultId)
                : new ShellRegistrationStatus(ShellRegistrationState.NotRegistered);
        }
        var registered = HandlerCommand.ExecutableOfDesktopEntry(entry);
        var state = HandlerCommand.Classify(registered, _executable, File.Exists);
        // Our entry may exist while the user or another package sent links elsewhere.
        return state == ShellRegistrationState.ThisCopy && foreignDefault
            ? new ShellRegistrationStatus(ShellRegistrationState.OtherCopy, defaultId)
            : new ShellRegistrationStatus(state, registered);
    }

    /// <inheritdoc/>
    public async Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default)
    {
        if (!HandlerCommand.FitsDesktopEntry(_executable))
            return new ShellRegistrationStatus(ShellRegistrationState.NotRegistered, null,
                "the program path contains a line break or control character; move Lunima to a plain folder");
        try
        {
            WriteFiles();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ShellRegistrationStatus(ShellRegistrationState.NotRegistered, null, ex.Message);
        }
        var problems = new List<string>();
        await RunReportingAsync(problems, "update-mime-database", [Path.Combine(_dataHome, "mime")], cancellationToken);
        await RunReportingAsync(problems, "update-desktop-database", [ApplicationsFolder], cancellationToken);
        await RunReportingAsync(problems, "xdg-mime",
            ["default", LinuxDesktopEntry.FileName, LinuxDesktopEntry.SchemeMimeType, LinuxDesktopEntry.DesignMimeType], cancellationToken);
        await VerifyDefaultAsync(problems, cancellationToken);
        return new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, _executable,
            problems.Count == 0 ? null : string.Join("; ", problems));
    }

    private void WriteFiles()
    {
        string? icon = null;
        if (_iconPng() is { } png)
        {
            icon = Path.Combine(_dataHome, "icons", IconFileName);
            Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
            File.WriteAllBytes(icon, png);
        }
        var mimePackages = Path.Combine(_dataHome, "mime", "packages");
        Directory.CreateDirectory(mimePackages);
        File.WriteAllText(Path.Combine(mimePackages, LinuxDesktopEntry.MimePackageFileName), LinuxDesktopEntry.MimePackage());
        Directory.CreateDirectory(ApplicationsFolder);
        var temporary = EntryPath + ".tmp";
        File.WriteAllText(temporary, LinuxDesktopEntry.Create(_executable, icon));
        File.Move(temporary, EntryPath, overwrite: true);
    }

    /// <summary>xdg-mime can exit cleanly without changing anything, so ask the desktop what it resolves now.</summary>
    private async Task VerifyDefaultAsync(List<string> problems, CancellationToken cancellationToken)
    {
        var handler = await DefaultHandlerAsync(cancellationToken);
        if (handler.Length > 0 && handler != LinuxDesktopEntry.FileName)
            problems.Add($"xdg-mime: {LinuxDesktopEntry.SchemeMimeType} opens with '{handler}'");
    }

    /// <summary>The desktop entry id the desktop opens <c>lunima://</c> links with; empty when none or unknown.</summary>
    private async Task<string> DefaultHandlerAsync(CancellationToken cancellationToken)
    {
        var query = await RunAsync("xdg-mime", ["query", "default", LinuxDesktopEntry.SchemeMimeType], cancellationToken);
        return query.Succeeded ? query.Output.Trim() : string.Empty;
    }

    private async Task<string?> ReadOwnEntryAsync(CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(EntryPath) ? await File.ReadAllTextAsync(EntryPath, cancellationToken) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the desktop entry <paramref name="id"/> is installed: a default naming a removed
    /// package must not keep this copy from registering.
    /// </summary>
    private bool DesktopEntryExists(string id)
    {
        var dataDirs = _toolEnvironment.TryGetValue("XDG_DATA_DIRS", out var configured) ? configured
            : Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } fromEnvironment ? fromEnvironment
            : DefaultDataDirs;
        var folders = new[] { _dataHome }.Concat(dataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries))
            .Select(folder => Path.Combine(folder, "applications"));
        // A file id "vendor-app.desktop" may also live at "vendor/app.desktop".
        var names = new[] { id }.Concat(Enumerable.Range(0, id.Length).Where(i => id[i] == '-')
            .Select(i => id[..i] + Path.DirectorySeparatorChar + id[(i + 1)..]));
        return folders.Any(folder => names.Any(name => File.Exists(Path.Combine(folder, name))));
    }

    /// <summary>Runs a desktop tool; a missing or failing one is reported, the others still run.</summary>
    private async Task RunReportingAsync(List<string> problems, string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await RunAsync(tool, arguments, cancellationToken);
        if (!result.Succeeded)
            problems.Add($"{tool}: {(result.Output.Length > 0 ? result.Output : $"exit code {result.ExitCode}")}");
    }

    private async Task<CliRunResult> RunAsync(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (!_launch.TryBuild(tool, arguments, null, _toolEnvironment, out var startInfo, out var error))
            return new CliRunResult(CliProcessRunner.StartFailedExitCode, error ?? tool);
        return await CliProcessRunner.RunAsync(startInfo, ToolTimeout, cancellationToken);
    }
}
