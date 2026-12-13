using Shouldly;
using UnitTests.Solvers;
using Xunit;

namespace UnitTests.Export;

/// <summary>Process fixtures wait for readable publication before issuing cancellation.</summary>
public class OwnedToolProcessScenariosTests
{
    /// <summary>A temporarily locked PID file must not fail the readiness wait.</summary>
    [SkippableFact]
    public async Task AwaitDescendant_WithLockedPidFile_WaitsUntilReadable()
    {
        await using var child = await ControlledSolverProcess.CreateAsync("pass");
        var path = Path.Combine(Path.GetDirectoryName(child.ScriptPath)!, "descendant.pid");
        File.WriteAllText(path, "0");
        try
        {
            Task waiting;
            using (var publication = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                waiting = OwnedToolProcessScenarios.AwaitDescendantAsync(child);
                waiting.IsCompleted.ShouldBeFalse();
            }
            await waiting.WaitAsync(ControlledSolverProcess.GuardTimeout);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
