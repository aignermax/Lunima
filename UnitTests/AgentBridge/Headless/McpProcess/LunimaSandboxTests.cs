using Shouldly;
using Xunit;

namespace UnitTests.AgentBridge.Headless.McpProcess;

/// <summary>Checks cleanup of per-user folders created by the native host.</summary>
public sealed class LunimaSandboxTests
{
    /// <summary>Sandbox cleanup removes nested files and folders on every platform.</summary>
    [Fact]
    public async Task DisposeAsync_RemovesSandboxContents()
    {
        var sandbox = LunimaSandbox.Create();
        var folder = Directory.CreateDirectory(sandbox.PathFor("nested-folder"));
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "settings.txt"), "sandbox");

        await sandbox.DisposeAsync();

        Directory.Exists(sandbox.Root).ShouldBeFalse();
    }

    /// <summary>Windows known folders and their files can carry the read-only attribute.</summary>
    [SkippableFact]
    public async Task DisposeAsync_RemovesReadOnlySandboxContents()
    {
        Skip.If(!OperatingSystem.IsWindows(), "Read-only known-folder attributes are Windows-specific.");

        var sandbox = LunimaSandbox.Create();
        var folder = Directory.CreateDirectory(sandbox.PathFor("known-folder"));
        var file = new FileInfo(Path.Combine(folder.FullName, "settings.txt"));
        await File.WriteAllTextAsync(file.FullName, "sandbox");
        file.Attributes |= FileAttributes.ReadOnly;
        folder.Attributes |= FileAttributes.ReadOnly;

        await sandbox.DisposeAsync();

        Directory.Exists(sandbox.Root).ShouldBeFalse();
    }
}
