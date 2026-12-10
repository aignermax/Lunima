using CAP_Core.Export.Processes;
using CAP_Core.Export.Contracts;

namespace CAP_Core.Export;

/// <summary>
/// Core service for GDS export functionality.
/// Detects Python/Nazca availability and executes Python scripts to generate GDS files.
/// </summary>
public class GdsExportService : IGdsExportSession
{
    private const string MinimumNazcaVersion = "0.5.0";
    private const string DefaultPythonCommand = "python3";
    /// <summary>Maximum execution time of an exported script before owned process retirement.</summary>
    public static readonly TimeSpan DefaultScriptTimeout = TimeSpan.FromMinutes(5);

    private readonly ProcessLaunchFactory _launchFactory;
    private readonly IPythonDiscovery _pythonDiscovery;
    private readonly TimeSpan _scriptTimeout;
    private readonly TimeSpan _packageProbeTimeout;
    private string? _customPythonPath;

    /// <summary>
    /// The last READY environment and the interpreter setting it was probed with. An export
    /// reuses it instead of spawning Python again; a not-ready result is never kept,
    /// so a fresh Nazca install is seen at once.
    /// </summary>
    private (string? Interpreter, PythonEnvironmentInfo Info)? _readyEnvironment;

    /// <summary>
    /// Initializes the service with a process launch factory and Python discovery service.
    /// </summary>
    /// <param name="launchFactory">Factory used to build process start info.</param>
    /// <param name="pythonDiscovery">Service used to locate a Python interpreter with Nazca.</param>
    /// <param name="scriptTimeout">Optional deadline for actual GDS script execution.</param>
    /// <param name="packageProbeTimeout">Optional deadline for package metadata probes.</param>
    public GdsExportService(ProcessLaunchFactory? launchFactory = null, IPythonDiscovery? pythonDiscovery = null,
        TimeSpan? scriptTimeout = null, TimeSpan? packageProbeTimeout = null)
    {
        _launchFactory   = launchFactory   ?? ProcessLaunchFactory.CreateDefault();
        _pythonDiscovery = pythonDiscovery ?? new PythonDiscoveryService(_launchFactory, packageProbeTimeout);
        _scriptTimeout = scriptTimeout ?? DefaultScriptTimeout;
        _packageProbeTimeout = packageProbeTimeout ?? PythonPackageProbe.DefaultTimeout;
    }

    /// <summary>
    /// Sets a custom Python path to use instead of system default.
    /// </summary>
    /// <param name="pythonPath">Path to Python executable, or null to use system default.</param>
    public void SetCustomPythonPath(string? pythonPath)
    {
        if (pythonPath != _customPythonPath)
            _readyEnvironment = null;
        _customPythonPath = pythonPath;
    }

    /// <summary>
    /// Gets the currently configured Python path (custom or default).
    /// </summary>
    public string GetCurrentPythonPath()
    {
        return _customPythonPath ?? _launchFactory.ResolveExecutable(DefaultPythonCommand) ?? DefaultPythonCommand;
    }

    /// <summary>
    /// Checks if Python and Nazca are available in the system.
    /// Uses custom Python path if configured, otherwise uses system default.
    /// </summary>
    /// <returns>Environment information including versions.</returns>
    public async Task<PythonEnvironmentInfo> CheckPythonEnvironmentAsync(CancellationToken cancellationToken = default)
    {
        PythonEnvironmentInfo result;
        try { result = await ProbeEnvironmentAsync(cancellationToken); }
        catch (TimeoutException ex)
        {
            // The interpreter search itself timed out (no configured interpreter): Python
            // exists, but no version or Nazca answer is known.
            result = new PythonEnvironmentInfo { PythonAvailable = true };
            RecordProbeTimeout(result, ex);
        }
        cancellationToken.ThrowIfCancellationRequested();
        _readyEnvironment = result.IsReady ? (_customPythonPath, result) : null;
        return result;
    }

    /// <summary>
    /// Probes the configured interpreter's version and installed Nazca metadata without importing Nazca.
    /// </summary>
    /// <returns>Environment information including versions.</returns>
    protected virtual async Task<PythonEnvironmentInfo> ProbeEnvironmentAsync(CancellationToken cancellationToken = default)
    {
        var result = new PythonEnvironmentInfo();

        var pythonVersion = await GetPythonVersionAsync(cancellationToken);
        if (!string.IsNullOrEmpty(pythonVersion))
        {
            result.PythonAvailable = true;
            result.PythonVersion = pythonVersion;

            try
            {
                var nazcaVersion = await GetNazcaVersionAsync(cancellationToken);
                if (!string.IsNullOrEmpty(nazcaVersion))
                {
                    result.NazcaAvailable = true;
                    result.NazcaVersion = nazcaVersion;
                }
            }
            catch (TimeoutException ex)
            {
                // Keep the Python version that did answer; only the Nazca check is inconclusive.
                RecordProbeTimeout(result, ex);
            }
        }

        return result;
    }

    private static void RecordProbeTimeout(PythonEnvironmentInfo info, TimeoutException error)
    {
        info.ProbeError = error.Message;
        info.ProbeTimeout = (error as PythonProbeTimeoutException)?.Timeout;
    }

    /// <summary>
    /// Exports to GDS by executing a Python script.
    /// </summary>
    /// <param name="scriptPath">Path to the Python script to execute.</param>
    /// <param name="generateGds">If true, attempts to generate GDS from the script.</param>
    /// <returns>Export result with status information.</returns>
    public virtual Task<GdsExportResult> ExportToGdsAsync(string scriptPath, bool generateGds) =>
        ExportCoreAsync(scriptPath, generateGds, CancellationToken.None);

    /// <summary>Executes an export under the caller's operation lifetime; cancellation drains the process before throwing.</summary>
    public virtual Task<GdsExportResult> ExportToGdsAsync(string scriptPath, bool generateGds,
        CancellationToken cancellationToken) => ExportCoreAsync(scriptPath, generateGds, cancellationToken);

    private async Task<GdsExportResult> ExportCoreAsync(string scriptPath, bool generateGds, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(scriptPath))
        {
            return new GdsExportResult
            {
                ScriptPath = scriptPath,
                Success = false,
                ErrorMessage = "Script file not found"
            };
        }

        if (!generateGds)
        {
            return new GdsExportResult
            {
                ScriptPath = scriptPath,
                Success = true,
                Status = "Script exported (GDS generation skipped)"
            };
        }

        var envInfo = _readyEnvironment is { } ready && ready.Interpreter == _customPythonPath
            ? ready.Info
            : await CheckPythonEnvironmentAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!envInfo.IsReady)
        {
            return new GdsExportResult
            {
                ScriptPath = scriptPath,
                Success = false,
                Status = $"GDS generation skipped: {envInfo.StatusMessage}",
                ErrorMessage = envInfo.StatusMessage
            };
        }

        try
        {
            var gdsPath = Path.ChangeExtension(scriptPath, ".gds");
            var (exitCode, output, error) = await ExecutePythonScriptAsync(scriptPath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var warnings = error.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("[Lunima] WARN:", StringComparison.Ordinal))
                .ToArray();

            if (exitCode == 0 && File.Exists(gdsPath))
            {
                return new GdsExportResult
                {
                    ScriptPath = scriptPath,
                    GdsPath = gdsPath,
                    Success = true,
                    Warnings = warnings,
                    Status = warnings.Length == 0 ? "Script and GDS exported successfully"
                        : "Script and GDS exported with warnings:" + Environment.NewLine
                            + string.Join(Environment.NewLine, warnings)
                };
            }

            var errorMsg = string.IsNullOrWhiteSpace(error) ? output : error;
            return new GdsExportResult
            {
                ScriptPath = scriptPath,
                Success = false,
                Status = "GDS generation failed",
                Warnings = warnings,
                ErrorMessage = $"Python script execution failed (exit code {exitCode}): {errorMsg}"
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new GdsExportResult
            {
                ScriptPath = scriptPath,
                Success = false,
                Status = "GDS generation failed",
                ErrorMessage = $"Error executing Python: {ex.Message}"
            };
        }
    }

    /// <summary>
    /// Resolves the Python command to use: custom path, then discovery service, then fallback.
    /// </summary>
    private async Task<string> ResolvePythonCommandAsync(CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(_customPythonPath))
            return _customPythonPath;

        var discovered = await _pythonDiscovery.FindFirstNazcaPythonPathAsync(cancellationToken);
        if (!string.IsNullOrEmpty(discovered))
            return discovered;

        return _launchFactory.ResolveExecutable(DefaultPythonCommand) ?? DefaultPythonCommand;
    }

    /// <summary>
    /// Gets the Python version string.
    /// </summary>
    private async Task<string?> GetPythonVersionAsync(CancellationToken cancellationToken)
    {
        var output = await ProbeVersionAsync(new[] { "--version" }, TimeSpan.FromSeconds(5), cancellationToken);
        if (string.IsNullOrWhiteSpace(output)) return null;
        var parts = output.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[1] : output.Trim();
    }

    private async Task<string?> GetNazcaVersionAsync(CancellationToken cancellationToken)
    {
        var command = await ResolvePythonCommandAsync(cancellationToken);
        return await PythonPackageProbe.GetVersionAsync(_launchFactory, command, "nazca", cancellationToken, _packageProbeTimeout);
    }

    private async Task<string?> ProbeVersionAsync(string[] arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = await ResolvePythonCommandAsync(cancellationToken);
            if (!_launchFactory.TryBuild(command, arguments, null, null, out var startInfo, out _)) return null;
            var result = await PythonProbeRunner.RunAsync(startInfo, timeout, cancellationToken);
            return result.ExitCode == 0 && !string.IsNullOrWhiteSpace(result.Output) ? result.Output.Trim() : null;
        }
        catch (Exception ex) when (ex is not TimeoutException && !cancellationToken.IsCancellationRequested) { return null; }
    }
    /// <summary>
    /// Executes a Python script file.
    /// </summary>
    private async Task<(int exitCode, string output, string error)> ExecutePythonScriptAsync(
        string scriptPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pythonCmd    = await ResolvePythonCommandAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var args         = new[] { scriptPath };
        var workingDir   = Path.GetDirectoryName(scriptPath);

        // PYTHONSAFEPATH: a leftover re.py/numpy.py NEXT TO the exported script must not
        // shadow the modules the Nazca run imports (see PythonModuleShadowing).
        if (!_launchFactory.TryBuild(pythonCmd, args, workingDir,
                PythonModuleShadowing.SafePathEnvironment, out var psi, out var launchError))
            return (-1, string.Empty, launchError ?? "Failed to build process start info");

        var result = await OwnedProcessCapture.RunAsync(psi, _scriptTimeout, cancellationToken);
        return result.TimedOut
            ? (-1, string.Empty, $"GDS script timed out after {_scriptTimeout.TotalSeconds:F0}s.")
            : (result.ExitCode, result.Output, result.Error);
    }
}
