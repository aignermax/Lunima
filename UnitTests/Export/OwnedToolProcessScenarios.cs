using UnitTests.Solvers;

namespace UnitTests.Export;

internal static class OwnedToolProcessScenarios
{
    internal static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(700);
    internal const string JsonOutput = """
        print('{"name":"fixture","components":[]}', flush=True)
        os._exit(0)
        """;

    internal static string RootExits(bool inheritPipes) => SpawnDescendant(inheritPipes) + "\n" + JsonOutput;

    internal static string SpawnDescendant(bool inheritPipes) => $$"""
        import subprocess
        descendant = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(60)"],
            stdout={{(inheritPipes ? "None" : "subprocess.DEVNULL")}},
            stderr={{(inheritPipes ? "None" : "subprocess.DEVNULL")}})
        descendant_pid_path = os.path.join(os.path.dirname(__file__), "descendant.pid")
        publish_fixture_signal(descendant_pid_path, descendant.pid)
        """;

    internal static async Task AwaitDescendantAsync(ControlledSolverProcess child)
    {
        using var deadline = new CancellationTokenSource(ControlledSolverProcess.GuardTimeout);
        var path = Path.Combine(Path.GetDirectoryName(child.ScriptPath)!, "descendant.pid");
        while (true)
        {
            try
            {
                if (File.Exists(path) && int.TryParse(await File.ReadAllTextAsync(path, deadline.Token), out _))
                    return;
            }
            catch (IOException)
            {
                // Atomic publication can briefly hold a Windows sharing lock after the path appears.
            }
            await Task.Delay(10, deadline.Token);
        }
    }

    internal static async Task CleanupAsync(ControlledSolverProcess child, Task running)
    {
        // Also rescue the intentionally defective baseline after its guard fails.
        // Observe the actual invocation before its process pipes are discarded.
        await child.TerminateChildrenAsync();
        try { await running.WaitAsync(ControlledSolverProcess.GuardTimeout); }
        catch when (running.IsCompleted) { }
    }
}
