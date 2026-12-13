using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

/// <summary>Raw diagnostics survive cancellation, timeout and independent log-storage failures.</summary>
public class FdtdRunLogTests
{
    [Theory]
    [InlineData(SubprocessJsonRunner.Outcome.Cancelled)]
    [InlineData(SubprocessJsonRunner.Outcome.TimedOut)]
    [InlineData(SubprocessJsonRunner.Outcome.StartFailed)]
    public async Task SavesBothStreamsForUnsuccessfulProcesses(SubprocessJsonRunner.Outcome outcome)
    {
        var directory = Path.Combine(Path.GetTempPath(), "lunima-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = FdtdSMatrixResult.Fail("failed");
            await FdtdRunLog.SaveAsync(result, new(outcome, -1, "raw stdout\r\n", "raw stderr\r", "launch error"), directory);
            result.RunLogError.ShouldBeNull();
            var text = await File.ReadAllTextAsync(result.RunLogPath!);
            text.ShouldContain(outcome.ToString());
            text.ShouldContain("raw stdout\r\n");
            text.ShouldContain("raw stderr\r");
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
