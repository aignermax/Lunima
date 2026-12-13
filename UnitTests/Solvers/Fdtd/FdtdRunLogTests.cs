using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

/// <summary>Raw diagnostics survive cancellation, timeout and independent log-storage failures.</summary>
public class FdtdRunLogTests
{
    [SkippableTheory]
    [InlineData(SubprocessJsonRunner.Outcome.Cancelled)]
    [InlineData(SubprocessJsonRunner.Outcome.TimedOut)]
    public async Task SavesBothStreamsForUnsuccessfulProcesses(SubprocessJsonRunner.Outcome outcome)
    {
        const string stdout = "raw stdout\r\nunterminated stdout";
        const string stderr = "raw stderr\rprogress\nunterminated stderr";
        await using var child = await ControlledSolverProcess.CreateAsync("""
            os.write(1, b"raw stdout\r\nunterminated stdout")
            os.write(2, b"raw stderr\rprogress\nunterminated stderr")
            time.sleep(60)
            """);
        using var cancellation = new CancellationTokenSource();
        var lines = new List<string>();
        var run = await SubprocessJsonRunner.RunAsync(child.StartInfo, string.Empty,
            TimeSpan.FromSeconds(3), cancellation.Token, line =>
            {
                lines.Add(line);
                if (line == "progress" && outcome == SubprocessJsonRunner.Outcome.Cancelled)
                    cancellation.Cancel();
            }).WaitAsync(ControlledSolverProcess.GuardTimeout);
        run.Outcome.ShouldBe(outcome);
        run.Stdout.ShouldBe(stdout);
        run.Stderr.ShouldBe(stderr);
        lines.ShouldBe(new[] { "raw stderr", "progress", "unterminated stderr" });
        child.ShouldHaveExited();
        var directory = Path.Combine(Path.GetTempPath(), "lunima-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = FdtdSMatrixResult.Fail("failed");
            await FdtdRunLog.SaveAsync(result, run, directory);
            result.RunLogError.ShouldBeNull();
            var text = await File.ReadAllTextAsync(result.RunLogPath!);
            text.ShouldContain(outcome.ToString());
            text.ShouldContain(stdout);
            text.ShouldContain(stderr);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SavesLaunchFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lunima-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = FdtdSMatrixResult.Fail("failed");
            await FdtdRunLog.SaveAsync(result,
                new(SubprocessJsonRunner.Outcome.StartFailed, -1, "", "", "launch error"), directory);
            result.RunLogError.ShouldBeNull();
            var text = await File.ReadAllTextAsync(result.RunLogPath!);
            text.ShouldContain("StartFailed");
            text.ShouldContain("launch error");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task UnwritableLogDoesNotDiscardSuccessfulPhysics()
    {
        var path = Path.GetTempFileName();
        try
        {
            var result = new FdtdSMatrixResult { Success = true };
            await FdtdRunLog.SaveAsync(result, new(SubprocessJsonRunner.Outcome.Completed, 0, "result", "", null), path);
            result.Success.ShouldBeTrue();
            result.RunLogPath.ShouldBeNull();
            result.RunLogError.ShouldNotBeNullOrWhiteSpace();
        }
        finally { File.Delete(path); }
    }
}
