using System.Diagnostics;
using CAP_Core.Export.Processes;
using CAP_Core.Solvers.Protocol;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>
/// Runs an external process that takes a JSON request on stdin and emits a JSON
/// result on stdout, with timeout, cancellation, and trailing-JSON extraction.
/// Shared by the mode-solver (python) and FDTD (docker) bridges so the
/// subprocess plumbing lives in exactly one place.
/// </summary>
public static class SubprocessJsonRunner
{
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How a subprocess run ended.</summary>
    public enum Outcome
    {
        /// <summary>Process exited on its own (check <see cref="RunResult.ExitCode"/>).</summary>
        Completed,
        /// <summary>Killed after exceeding the timeout.</summary>
        TimedOut,
        /// <summary>Killed because the caller cancelled.</summary>
        Cancelled,
        /// <summary>Process could not be started (e.g. executable not found).</summary>
        StartFailed,
    }

    /// <summary>Outcome plus captured streams of a subprocess run.</summary>
    public readonly record struct RunResult(
        Outcome Outcome, int ExitCode, string Stdout, string Stderr, string? StartError);

    /// <summary>
    /// Starts the process described by <paramref name="startInfo"/>, writes
    /// <paramref name="stdinPayload"/> to its stdin, and captures stdout/stderr.
    /// Kills the process on timeout or cancellation.
    /// </summary>
    /// <param name="onStderrLine">
    /// Optional callback invoked for each stderr line as it arrives (used to surface
    /// live solver progress). Called on a background thread.
    /// </param>
    public static async Task<RunResult> RunAsync(
        ProcessStartInfo startInfo, string stdinPayload, TimeSpan timeout, CancellationToken ct,
        Action<string>? onStderrLine = null)
    {
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        // Meep/tqdm progress uses UTF-8 block glyphs; decode them correctly so the
        // status text isn't mojibake (the caller still strips the bar art for display).
        startInfo.StandardOutputEncoding = System.Text.Encoding.UTF8;
        startInfo.StandardErrorEncoding = System.Text.Encoding.UTF8;

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lifetime.CancelAfter(timeout);
        OwnedProcess process;

        try
        {
            process = OwnedProcess.Start(startInfo);
        }
        catch (Exception ex)
        {
            return new RunResult(Outcome.StartFailed, -1, string.Empty, string.Empty, ex.Message);
        }

        await using var owner = process;
        // Keep draining pipes through termination so cancellation cannot discard diagnostics.
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = ReadStderrAsync(process, onStderrLine);
        var inputTask = WriteInputAsync(process, stdinPayload, lifetime.Token);
        var exitTask = process.WaitForExitAsync(lifetime.Token);
        Task[] operations = [stdoutTask, stderrTask, inputTask, exitTask];
        var completed = false;
        try
        {
            await AwaitOperationsAsync(operations, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            await process.StopAsync();
            completed = true;
            return new RunResult(Outcome.Completed, process.ExitCode,
                await stdoutTask, await stderrTask, null);
        }
        catch (Exception) when (lifetime.IsCancellationRequested)
        {
            var outcome = ct.IsCancellationRequested ? Outcome.Cancelled : Outcome.TimedOut;
            await StopAsync(process, lifetime, operations);
            completed = true;
            return new RunResult(outcome, -1, await stdoutTask, await stderrTask, null);
        }
        finally
        {
            if (!completed)
                await StopAsync(process, lifetime, operations);
        }
    }

    private static async Task WriteInputAsync(OwnedProcess process, string payload, CancellationToken ct)
    {
        await process.StandardInput.WriteAsync(payload.AsMemory(), ct);
        await process.StandardInput.FlushAsync(ct);
        process.StandardInput.Close();
    }

    private static async Task AwaitOperationsAsync(Task[] operations, CancellationToken ct)
    {
        var pending = operations.ToList();
        while (pending.Count > 0)
        {
            // WhenAll delays reporting a broken pipe until the still-running child exits.
            var finished = await Task.WhenAny(pending).WaitAsync(ct);
            await finished;
            pending.Remove(finished);
        }
    }

    private static async Task StopAsync(OwnedProcess process, CancellationTokenSource lifetime, Task[] operations)
    {
        await process.StopAsync();
        await lifetime.CancelAsync();
        using var cleanup = new CancellationTokenSource(CleanupTimeout);
        try { await Task.WhenAll(operations).WaitAsync(cleanup.Token); }
        catch (Exception) when (!cleanup.IsCancellationRequested)
        { /* Observe the canceled or failed pipe operations before disposing their streams. */ }
        await process.WaitForExitAsync(cleanup.Token);
    }

    private static async Task<string> ReadStderrAsync(
        OwnedProcess process, Action<string>? onLine)
    {
        var sb = new System.Text.StringBuilder();
        var line = new System.Text.StringBuilder();
        var buffer = new char[4096];
        int count;
        while ((count = await process.StandardError.ReadAsync(buffer.AsMemory())) != 0)
        {
            sb.Append(buffer, 0, count);
            if (onLine == null) continue;
            for (var i = 0; i < count; i++)
            {
                if (buffer[i] is '\r' or '\n')
                    ReportLine(line, onLine);
                else
                    line.Append(buffer[i]);
            }
        }
        if (onLine != null) ReportLine(line, onLine);
        return sb.ToString();
    }

    private static void ReportLine(System.Text.StringBuilder line, Action<string> onLine)
    {
        var text = line.ToString().Trim();
        line.Clear();
        if (text.Length > 0) onLine(text);
    }

    /// <summary>
    /// Walks stdout from the bottom up and returns the first line that parses as
    /// a JSON object — robust against library log chatter printed before the result.
    /// </summary>
    public static string? ExtractTrailingJsonLine(string stdout) => TrailingJsonObject.Extract(stdout);

}
