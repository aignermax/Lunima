using System.Diagnostics;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>Substitutable process boundary for solver orchestration and cleanup.</summary>
public interface ISolverProcessRunner
{
    /// <summary>Runs a solver command with bounded lifetime and optional progress output.</summary>
    Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo, string stdinPayload,
        TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null);
}

/// <summary>Runs solver commands through the shared owned-process implementation.</summary>
public sealed class SolverProcessRunner : ISolverProcessRunner
{
    /// <inheritdoc/>
    public Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo, string stdinPayload,
        TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null) =>
        SubprocessJsonRunner.RunAsync(startInfo, stdinPayload, timeout, ct, onStderrLine);
}
