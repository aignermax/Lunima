using CAP_Core.Export.Contracts;
using CAP_Core.Export.Processes;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CAP_Core.Export;

/// <summary>
/// Discovers Python installations with Nazca in common locations.
/// Supports system Python, virtual environments, and conda environments.
/// </summary>
public class PythonDiscoveryService : CAP_Core.Export.Contracts.IPythonDiscovery
{
    private readonly ProcessLaunchFactory _launchFactory;
    private readonly Func<ProcessStartInfo, TimeSpan, CancellationToken, Task<CapturedProcessResult>> _runProbe;
    private readonly TimeSpan _packageProbeTimeout;
    private readonly Func<bool, IEnumerable<(string Path, string Source)>> _candidates;

    /// <summary>
    /// Initializes a new instance of <see cref="PythonDiscoveryService"/>.
    /// </summary>
    /// <param name="launchFactory">Factory used to build process start infos.</param>
    /// <param name="packageProbeTimeout">Optional deadline for package metadata probes.</param>
    public PythonDiscoveryService(ProcessLaunchFactory? launchFactory = null, TimeSpan? packageProbeTimeout = null)
        : this(launchFactory, OwnedProcessCapture.RunAsync, packageProbeTimeout: packageProbeTimeout)
    {
    }

    /// <param name="launchFactory">Factory used to build process start infos.</param>
    /// <param name="runProbe">Runs one probe command; replaceable in tests.</param>
    /// <param name="candidates">Candidate interpreters in priority order (argument: resolve
    /// system commands to paths); defaults to the platform discovery sources.</param>
    /// <param name="packageProbeTimeout">Optional deadline for package metadata probes.</param>
    internal PythonDiscoveryService(ProcessLaunchFactory? launchFactory,
        Func<ProcessStartInfo, TimeSpan, CancellationToken, Task<CapturedProcessResult>> runProbe,
        Func<bool, IEnumerable<(string Path, string Source)>>? candidates = null,
        TimeSpan? packageProbeTimeout = null)
    {
        _launchFactory = launchFactory ?? ProcessLaunchFactory.CreateDefault();
        _runProbe = runProbe;
        _candidates = candidates ?? PlatformCandidates;
        _packageProbeTimeout = packageProbeTimeout ?? PythonPackageProbe.DefaultTimeout;
    }

    /// <summary>
    /// Discovers Python installations with Nazca in common locations.
    /// Searches system commands, active venv, and common venv directories.
    /// A candidate that cannot be started is skipped; the search continues with the next one.
    /// A package-probe timeout is rethrown only when no candidate with Nazca was found.
    /// </summary>
    /// <returns>List of Python installations that have Nazca installed.</returns>
    public virtual async Task<List<PythonInstallation>> DiscoverPythonWithNazcaAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TimeoutException? timeout = null;
        var found = new List<PythonInstallation>();
        var checkedPaths = new HashSet<string>();
        foreach (var (path, source) in _candidates(true))
        {
            if (!checkedPaths.Add(path))
                continue;
            PythonInstallation? installation;
            try { installation = await CheckPythonInstallation(path, source, probeGdsFactory: true, cancellationToken: cancellationToken); }
            catch (TimeoutException ex) { timeout = ex; continue; }
            if (installation?.HasNazca == true)
                found.Add(installation);
        }
        if (found.Count == 0 && timeout != null) throw timeout;
        return found;
    }

    /// <summary>
    /// Returns the path of the first discovered Python with a Nazca module, checking
    /// sources in priority order (active venv → installed interpreters → "py" launcher →
    /// common venvs) and stopping at the first match. Cheaper than
    /// <see cref="DiscoverPythonWithNazcaAsync"/> for the common "just give me one that
    /// works" case (e.g. resolving the preview interpreter at startup), since it does not
    /// probe every candidate. Returns <c>null</c> if none is found.
    /// </summary>
    public async Task<string?> FindFirstNazcaPythonPathAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TimeoutException? timeout = null;
        foreach (var (path, source) in _candidates(false))
        {
            PythonInstallation? install;
            try { install = await CheckPythonInstallation(path, source, cancellationToken: cancellationToken); }
            catch (TimeoutException ex) { timeout = ex; continue; }
            if (install?.HasNazca == true)
                return install.Path;
        }
        if (timeout != null) throw timeout;
        return null;
    }

    /// <summary>
    /// Candidate interpreters in priority order: active venv, installed interpreters
    /// (Windows, macOS), standard system commands, common venv directories.
    /// </summary>
    /// <param name="resolveSystemCommands">Resolve system commands to full paths (for de-duplication).</param>
    private IEnumerable<(string Path, string Source)> PlatformCandidates(bool resolveSystemCommands)
    {
        var venvPython = GetActiveVenvPython();
        if (venvPython != null)
            yield return (venvPython, "Active venv");

        // Windows: full paths of installed interpreters (py-launcher / installer).
        // These resolve to real python.exe files that run reliably from a GUI process,
        // unlike the bare "py"/"python" PATH entries which are often Microsoft Store
        // execution-alias stubs that fail when launched with redirected I/O.
        foreach (var installPath in GetWindowsPythonInstallPaths())
            yield return (installPath, "Installed");

        // macOS: full paths of installed interpreters (Homebrew, framework, pyenv).
        foreach (var installPath in GetMacOsPythonInstallPaths())
            yield return (installPath, "Installed");

        foreach (var command in GetSystemPythonCommands())
        {
            var path = resolveSystemCommands ? ResolvePythonPath(command) : command;
            if (path != null)
                yield return (path, "System");
        }

        foreach (var venvPath in GetCommonVenvDirectories())
            yield return (venvPath, GetVenvSource(venvPath));
    }

    /// <summary>
    /// Checks if a specific Python path has Nazca installed and retrieves version info.
    /// </summary>
    /// <param name="pythonPath">Path to Python executable or command name.</param>
    /// <param name="source">Human-readable origin label for the installation.</param>
    /// <param name="probeGdsFactory">When true, additionally probes the gdsfactory version
    /// Off by default so health checks that only need Nazca avoid an extra subprocess.</param>
    /// <returns>Installation info with versions, or null if Python not accessible.</returns>
    /// <remarks>Candidates that cannot be started and failed probes yield null; a Nazca probe
    /// timeout and shared launcher failures (for example an unloadable native library) propagate.</remarks>
    public virtual async Task<PythonInstallation?> CheckPythonInstallation(
        string pythonPath, string source, bool probeGdsFactory = false, CancellationToken cancellationToken = default)
    {
        try
        {
            var pythonVersion = await GetPythonVersion(pythonPath, cancellationToken);
            if (pythonVersion == null)
                return null;

            var nazcaVersion = await GetPackageVersion(pythonPath, "nazca", cancellationToken);
            var gdsFactoryVersion = probeGdsFactory ? await GetOptionalPackageVersion(pythonPath, "gdsfactory", cancellationToken) : null;

            return new PythonInstallation
            {
                Path = pythonPath,
                Source = source,
                PythonVersion = pythonVersion,
                NazcaVersion = nazcaVersion,
                GdsFactoryVersion = gdsFactoryVersion
            };
        }
        catch (System.ComponentModel.Win32Exception error) when (
            !cancellationToken.IsCancellationRequested && CandidateStartFailure.IsCandidateLocal(error))
        {
            // This interpreter cannot be started (missing, not executable, wrong format, blocked);
            // the next candidate may still work. Shared launcher failures are not caught here.
            Trace.TraceWarning("Python candidate '{0}' ({1}) could not be started: {2} (error {3}).",
                pythonPath, source, error.Message, error.NativeErrorCode);
            return null;
        }
    }

    /// <summary>
    /// Gets the Python executable path from the active virtual environment.
    /// Checks VIRTUAL_ENV environment variable.
    /// </summary>
    private static string? GetActiveVenvPython()
    {
        var venvPath = Environment.GetEnvironmentVariable("VIRTUAL_ENV");
        if (string.IsNullOrEmpty(venvPath))
            return null;

        var pythonPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? System.IO.Path.Combine(venvPath, "Scripts", "python.exe")
            : System.IO.Path.Combine(venvPath, "bin", "python");

        return File.Exists(pythonPath) ? pythonPath : null;
    }

    /// <summary>
    /// Gets standard Python command names for the current platform, probing absolute
    /// well-known paths via the launch factory before falling back to PATH names.
    /// On Windows only the "py" launcher is returned (Microsoft Store stubs are avoided).
    /// </summary>
    private IReadOnlyList<string> GetSystemPythonCommands()
    {
        // On Windows we deliberately probe ONLY "py" (the official launcher), never
        // bare "python"/"python3": those usually resolve to the Microsoft Store
        // execution-alias stub, and starting that stub from a GUI process can block
        // indefinitely (it triggers Store/App-Installer activation that never returns).
        // Real interpreters are found via the filesystem scan in
        // GetWindowsPythonInstallPaths instead.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return new[] { "py" };

        // On macOS and Linux, probe absolute well-known paths first so the factory's
        // resolver is consulted before falling back to unqualified PATH names.
        var resolved3 = _launchFactory.ResolveExecutable("python3");
        var resolved  = _launchFactory.ResolveExecutable("python");

        var commands = new List<string>();
        if (resolved3 != null) commands.Add(resolved3);
        if (resolved  != null && resolved != resolved3) commands.Add(resolved);
        return commands;
    }

    /// <summary>
    /// Searches common virtual environment directories for Python installations.
    /// </summary>
    private static List<string> GetCommonVenvDirectories()
    {
        var pythonPaths = new List<string>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // ~/.venvs/*/bin/python or ~/.venvs/*/Scripts/python.exe
        var venvsDir = System.IO.Path.Combine(home, ".venvs");
        if (Directory.Exists(venvsDir))
        {
            pythonPaths.AddRange(FindPythonInVenvs(venvsDir));
        }

        // <AppBase>/venv/bin/python — use AppContext.BaseDirectory, not
        // Directory.GetCurrentDirectory(): on macOS Finder launches the app with cwd='/'
        // so a relative probe would always miss.
        var localVenv = System.IO.Path.Combine(AppContext.BaseDirectory, "venv");
        if (Directory.Exists(localVenv))
        {
            var pythonPath = GetPythonPathInVenv(localVenv);
            if (pythonPath != null)
                pythonPaths.Add(pythonPath);
        }

        return pythonPaths;
    }

    /// <summary>
    /// Finds full paths of installed Python interpreters on Windows by scanning the
    /// standard install roots used by the py-launcher / python.org installers:
    /// <c>%LOCALAPPDATA%\Python\*</c> (py-manager pythoncore builds),
    /// <c>%LOCALAPPDATA%\Programs\Python\*</c> (per-user installer) and
    /// <c>%ProgramFiles%\Python*</c> (machine-wide installer). Returns an empty list
    /// on non-Windows platforms. Each path is a real <c>python.exe</c> so it can be
    /// launched directly without going through a PATH execution-alias stub.
    /// </summary>
    private static List<string> GetWindowsPythonInstallPaths()
        => PythonInstallPathScanner.WindowsInstallPaths();

    /// <summary>
    /// Finds full paths of installed Python interpreters on macOS by consulting the
    /// launch factory's well-known path list (Homebrew, /usr/local, Python.framework,
    /// pyenv shims). Returns an empty list on non-macOS platforms. Each returned path
    /// passes <see cref="File.Exists"/> so callers can launch without PATH fallback.
    /// </summary>
    private List<string> GetMacOsPythonInstallPaths()
        => PythonInstallPathScanner.MacOsInstallPaths(_launchFactory);

    /// <summary>
    /// Finds Python executables in subdirectories of a venv parent directory.
    /// </summary>
    private static List<string> FindPythonInVenvs(string venvsParentDir)
    {
        var pythonPaths = new List<string>();

        try
        {
            foreach (var dir in Directory.GetDirectories(venvsParentDir))
            {
                var pythonPath = GetPythonPathInVenv(dir);
                if (pythonPath != null)
                    pythonPaths.Add(pythonPath);
            }
        }
        catch
        {
            // Ignore access errors
        }

        return pythonPaths;
    }

    /// <summary>
    /// Gets the Python executable path within a venv directory.
    /// </summary>
    private static string? GetPythonPathInVenv(string venvDir)
    {
        var pythonPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? System.IO.Path.Combine(venvDir, "Scripts", "python.exe")
            : System.IO.Path.Combine(venvDir, "bin", "python");

        return File.Exists(pythonPath) ? pythonPath : null;
    }

    /// <summary>
    /// Extracts a user-friendly source name from a venv path.
    /// </summary>
    private static string GetVenvSource(string venvPath)
    {
        var dirName = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(venvPath));
        return string.IsNullOrEmpty(dirName) ? "venv" : $"venv: {dirName}";
    }

    /// <summary>
    /// Resolves a Python command to its full path for deduplication, using the launch
    /// factory's executable resolver to probe absolute well-known paths before PATH.
    /// </summary>
    private string? ResolvePythonPath(string command)
    {
        var resolved = _launchFactory.ResolveExecutable(command);
        if (resolved == null) return null;

        // If the factory returned an absolute path that exists, use it directly.
        if (System.IO.Path.IsPathRooted(resolved) && File.Exists(resolved))
            return resolved;

        // The factory fell back to the bare name (PATH resolution at Start time);
        // return it as-is so the caller can still deduplicate by command name.
        return resolved;
    }

    /// <summary>
    /// Gets the Python version string.
    /// </summary>
    private async Task<string?> GetPythonVersion(string pythonPath, CancellationToken cancellationToken)
    {
        var result = await RunCommandAsync(pythonPath, new[] { "--version" }, TimeSpan.FromSeconds(5), cancellationToken);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.Output)) return null;
        var parts = result.Output.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[1] : result.Output.Trim();
    }

    private Task<string?> GetPackageVersion(string pythonPath, string moduleName, CancellationToken cancellationToken) =>
        PythonPackageProbe.GetVersionAsync(_launchFactory, pythonPath, moduleName, cancellationToken, _packageProbeTimeout, _runProbe);

    /// <summary>
    /// Probes an optional extra (gdsfactory) after Nazca already answered: a timeout here
    /// leaves the version unknown instead of discarding the Nazca interpreter.
    /// </summary>
    private async Task<string?> GetOptionalPackageVersion(string pythonPath, string moduleName, CancellationToken cancellationToken)
    {
        try { return await GetPackageVersion(pythonPath, moduleName, cancellationToken); }
        catch (TimeoutException) when (!cancellationToken.IsCancellationRequested) { return null; }
    }

    private Task<(int ExitCode, string Output, string Error)> RunCommandAsync(
        string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_launchFactory.TryBuild(fileName, arguments, null, null, out var startInfo, out _))
            return Task.FromResult((-1, string.Empty, "Failed to build process start info."));
        return RunVersionProbeAsync(startInfo, timeout, cancellationToken);
    }

    private async Task<(int ExitCode, string Output, string Error)> RunVersionProbeAsync(
        ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var result = await _runProbe(startInfo, timeout, cancellationToken).ConfigureAwait(false);
        return result.TimedOut ? (-1, string.Empty, "Probe timed out.") : (result.ExitCode, result.Output, result.Error);
    }
}
