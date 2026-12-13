using CAP_Core.Export;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>Best-effort removal of obsolete Meep images after successful provisioning.</summary>
internal sealed class MeepImageCleanup(ProcessLaunchFactory factory, ISolverProcessRunner runner, string dockerExe)
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);

    internal async Task RemoveObsoleteAsync(string currentTag, CancellationToken ct)
    {
        if (!currentTag.StartsWith("lunima-meep:", StringComparison.Ordinal)) return;
        try
        {
            var images = await RunAsync(["image", "ls", "--no-trunc", "--filter", "reference=lunima-meep:*",
                "--format", "{{.Repository}}:{{.Tag}} {{.ID}}"], ct);
            if (!Succeeded(images)) return;
            var entries = images!.Value.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length == 2).ToArray();
            var currentIds = entries.Where(parts => parts[0] == currentTag).Select(parts => parts[1]).ToHashSet();
            foreach (var entry in entries)
            {
                if (!entry[0].StartsWith("lunima-meep:", StringComparison.Ordinal) || entry[0] == currentTag
                    || currentIds.Contains(entry[1])) continue;
                var running = await RunAsync(["ps", "-q", "--filter", $"ancestor={entry[1]}"], ct);
                if (!Succeeded(running) || !string.IsNullOrWhiteSpace(running!.Value.Stdout)) continue;
                // Removing only our tag preserves foreign references and supports multi-tag images.
                await RunAsync(["image", "rm", entry[0]], ct);
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Cleanup must not prevent use of an image that was successfully built.
        }
    }

    private async Task<SubprocessJsonRunner.RunResult?> RunAsync(string[] args, CancellationToken ct)
    {
        if (!factory.TryBuild(dockerExe, args, null, null, out var start, out _)) return null;
        return await runner.RunAsync(start, string.Empty, CommandTimeout, ct);
    }

    private static bool Succeeded(SubprocessJsonRunner.RunResult? result) =>
        result is { Outcome: SubprocessJsonRunner.Outcome.Completed, ExitCode: 0 };
}
