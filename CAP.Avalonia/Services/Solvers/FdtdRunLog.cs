using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>Preserves solver streams outside the disposable simulation directory.</summary>
internal static class FdtdRunLog
{
    internal static async Task SaveAsync(FdtdSMatrixResult result, SubprocessJsonRunner.RunResult run,
        string? directory = null)
    {
        try
        {
            directory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Lunima", "logs", "fdtd");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"fdtd-{Guid.NewGuid():N}.log");
            await File.WriteAllTextAsync(path,
                $"Outcome: {run.Outcome}; exit code: {run.ExitCode}\n{run.StartError}\n--- stdout ---\n{run.Stdout}\n--- stderr ---\n{run.Stderr}");
            result.RunLogPath = path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.RunLogError = ex.Message;
        }
    }
}
