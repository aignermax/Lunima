using Shouldly;

namespace UnitTests.AgentBridge.Headless.McpProcess;

/// <summary>Checks window tools in an actual windowless MCP process.</summary>
public sealed class WindowlessCaptureProcessTests
{
    /// <summary>Lists no windows and explains how to recover from unsupported window capture.</summary>
    [SkippableFact]
    public async Task CliWithoutDesktopLifetime_ListsNoWindows_AndExplainsUnsupportedCapture()
    {
        var build = LunimaDesktopBuild.Find();
        Skip.If(build == null, "Build CAP.Desktop before running the windowless process test.");
        build!.StaleReason().ShouldBeNull();
        await using var sandbox = LunimaSandbox.Create();
        await using var server = McpStdioProcessClient.Start(build.StartInfo(sandbox, "mcp"));
        var listed = await server.RequestAsync("tools/call", new { name = "list_windows", arguments = new { } });
        listed.GetProperty("isError").GetBoolean().ShouldBeFalse();
        listed.GetProperty("content")[0].GetProperty("text").GetString().ShouldBe("[]");
        var capture = await server.RequestAsync("tools/call", new { name = "screenshot", arguments = new { window = "42" } });
        capture.GetProperty("isError").GetBoolean().ShouldBeTrue();
        capture.GetProperty("content")[0].GetProperty("text").GetString().ShouldContain("unsupported");
        (await server.CloseInputAndWaitForExitAsync(TimeSpan.FromSeconds(15))).ShouldBe(0);
    }
}
