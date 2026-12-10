using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Protocol;
using CAP.Avalonia.Services.AiTools.GridTools;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge;

/// <summary>
/// A failed in-app assistant tool reached over the MCP bridge must come back as a tool
/// execution error (<c>isError: true</c>) with its reason, not as success-shaped text.
/// </summary>
public class AiToolAdapterErrorTests
{
    private static async Task<(bool IsError, string Text)> CallAsync(
        McpJsonRpcDispatcher dispatcher, string tool, string arguments)
    {
        var request = $$$"""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"{{{tool}}}","arguments":{{{arguments}}}}}""";
        var reply = await dispatcher.DispatchAsync(AgentBridgeTestStack.Parse(request), CancellationToken.None);
        reply.ShouldNotBeNull();
        var result = AgentBridgeTestStack.Parse(reply).GetProperty("result");
        return (result.GetProperty("isError").GetBoolean(),
            result.GetProperty("content")[0].GetProperty("text").GetString() ?? "");
    }

    /// <summary>The assistant's own <c>place_component</c>, exposed without the native bridge tool.</summary>
    private static McpJsonRpcDispatcher AssistantPlacement(HeadlessAgentSession session) =>
        AgentBridgeTestStack.Dispatcher(new PlaceComponentTool(session.Services.GetRequiredService<IAiGridService>()));

    [AvaloniaFact]
    public async Task AssistantPlaceComponent_UnknownType_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(AssistantPlacement(session), "place_component",
            """{"component_type":"No Such Component","x":100,"y":100}""");

        isError.ShouldBeTrue(text);
        text.ShouldContain("'No Such Component' not found");
    }

    [AvaloniaFact]
    public async Task AssistantPlaceComponent_KnownType_IsNotError()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(AssistantPlacement(session), "place_component",
            """{"component_type":"1x2 MMI Splitter","x":100,"y":100}""");

        isError.ShouldBeFalse(text);
        text.ShouldStartWith("Placed");
    }

    [AvaloniaFact]
    public async Task BridgePlaceComponent_UnknownType_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(session.Dispatcher, "place_component",
            """{"type":"No Such Component","x":100,"y":100}""");

        isError.ShouldBeTrue(text);
        text.ShouldNotBeNullOrWhiteSpace();
    }

    [AvaloniaFact]
    public async Task AdaptedCopyComponent_UnknownSource_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(session.Dispatcher, "copy_component",
            """{"source_id":"ghost","x":100,"y":100}""");

        isError.ShouldBeTrue(text);
        text.ShouldContain("'ghost' not found");
    }

    [AvaloniaFact]
    public async Task AdaptedInspectGroup_UnknownGroup_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(session.Dispatcher, "inspect_group", """{"group_id":"ghost"}""");

        isError.ShouldBeTrue(text);
        text.ShouldContain("'ghost' is not a group");
    }

    [AvaloniaFact]
    public async Task AdaptedRunSimulation_EmptyCanvas_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        var (isError, text) = await CallAsync(session.Dispatcher, "run_simulation", "{}");

        isError.ShouldBeTrue(text);
        text.ShouldContain("No components");
    }

    [Fact]
    public async Task SuccessfulResultMentioningErrors_IsNotError()
    {
        var dispatcher = AgentBridgeTestStack.Dispatcher(
            new FixedAiTool("get_grid_state", """{"errors":0,"message":"Failed checks: none"}"""));

        var (isError, text) = await CallAsync(dispatcher, "get_grid_state", "{}");

        isError.ShouldBeFalse();
        text.ShouldContain("errors");
    }
}
