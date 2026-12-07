using Shouldly;
using Xunit;

namespace UnitTests.AgentBridge.Headless.McpProcess;

/// <summary>Verifies cleanup of the private profile used by process tests.</summary>
public sealed class LunimaSandboxTests
{
    [SkippableFact]
    public async Task DisposeAsync_RemovesWindowsReadOnlyProfileEntries()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Windows shell folders carry read-only attributes.");
        var sandbox = LunimaSandbox.Create();
        var programs = Path.Combine(sandbox.Environment["APPDATA"], "Microsoft", "Windows", "Start Menu", "Programs");
        Directory.CreateDirectory(programs);
        var file = Path.Combine(programs, "desktop.ini");
        await File.WriteAllTextAsync(file, "[.ShellClassInfo]");
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
        File.SetAttributes(programs, File.GetAttributes(programs) | FileAttributes.ReadOnly);
        File.SetAttributes(sandbox.Root, File.GetAttributes(sandbox.Root) | FileAttributes.ReadOnly);

        try
        {
            await sandbox.DisposeAsync();
            Directory.Exists(sandbox.Root).ShouldBeFalse();
        }
        finally
        {
            foreach (var path in new[] { file, programs, sandbox.Root })
                if (Path.Exists(path))
                    File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            await sandbox.DisposeAsync();
        }
    }

    [Fact]
    public async Task DisposeAsync_RemovesOrdinaryContents_AndCanBeRepeated()
    {
        var sandbox = LunimaSandbox.Create();
        await File.WriteAllTextAsync(sandbox.PathFor("journey.lun"), "{}");

        await sandbox.DisposeAsync();
        await sandbox.DisposeAsync();

        Directory.Exists(sandbox.Root).ShouldBeFalse();
    }
}
