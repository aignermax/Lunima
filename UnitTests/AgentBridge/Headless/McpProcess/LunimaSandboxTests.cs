using Shouldly;
using Xunit;

namespace UnitTests.AgentBridge.Headless.McpProcess;

/// <summary>Checks cleanup of per-user folders created by the native host.</summary>
public sealed class LunimaSandboxTests
{
    /// <summary>Windows known folders and their files can carry the read-only attribute.</summary>
    [Fact]
    public async Task DisposeAsync_RemovesReadOnlySandboxContents()
    {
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
