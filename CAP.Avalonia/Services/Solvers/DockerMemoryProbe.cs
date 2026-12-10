using System.Globalization;
using CAP_Core.Export;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>
/// Asks Docker how much memory its engine may use (<c>docker info --format {{.MemTotal}}</c>).
/// On Windows and macOS that is the Docker Desktop VM's limit, which bounds a Meep run more
/// tightly than the host's RAM.
/// </summary>
public sealed class DockerMemoryProbe
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(15);
    private readonly ProcessLaunchFactory _launchFactory;
    private readonly string _dockerExe;

    /// <summary>Creates a probe that launches Docker through <paramref name="launchFactory"/>.</summary>
    public DockerMemoryProbe(ProcessLaunchFactory? launchFactory = null)
    {
        _launchFactory = launchFactory ?? ProcessLaunchFactory.CreateDefault();
        _dockerExe = _launchFactory.ResolveExecutable("docker") ?? "docker";
    }

    /// <summary>The engine's memory in bytes, or null when Docker cannot be asked or does not answer.</summary>
    public async Task<long?> QueryAsync(CancellationToken ct)
    {
        var args = new[] { "info", "--format", "{{.MemTotal}}" };
        if (!_launchFactory.TryBuild(_dockerExe, args, null, null, out var startInfo, out _))
            return null;
        var run = await SubprocessJsonRunner.RunAsync(startInfo, string.Empty, QueryTimeout, ct).ConfigureAwait(false);
        if (run.Outcome != SubprocessJsonRunner.Outcome.Completed || run.ExitCode != 0)
            return null;
        return Parse(run.Stdout);
    }

    /// <summary>Bytes from <c>docker info</c>'s MemTotal output, or null when it is not a positive number.</summary>
    internal static long? Parse(string stdout) =>
        long.TryParse(stdout.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) && bytes > 0
            ? bytes
            : null;
}
