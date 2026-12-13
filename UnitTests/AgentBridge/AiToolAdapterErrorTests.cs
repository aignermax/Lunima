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

    private const string CornerstonePdk = "CornerStone SiN 300nm";

    /// <summary>Places a grating coupler (o1 planar, o2 vertical fiber port) and two straights.</summary>
    private static async Task<(string Grating, string First, string Second)> GratingAndTwoStraightsAsync(
        HeadlessAgentSession session)
    {
        async Task<string> Place(string type, int x, int y)
        {
            var (isError, text) = await CallAsync(session.Dispatcher, "place_component",
                $$"""{"type":"{{type}}","pdk":"{{CornerstonePdk}}","x":{{x}},"y":{{y}}}""");
            isError.ShouldBeFalse(text);
            return session.Main.Canvas.Components[^1].Component.Identifier;
        }

        return (await Place("Grating Coupler Elliptical", 0, 200),
            await Place("Straight", 600, 200), await Place("Straight", 600, 800));
    }

    private static string Connect(string from, string to, string? fromPin = null) => fromPin == null
        ? $$"""{"from_component":"{{from}}","to_component":"{{to}}"}"""
        : $$"""{"from_component":"{{from}}","from_pin":"{{fromPin}}","to_component":"{{to}}"}""";

    [AvaloniaFact]
    public async Task AssistantCreateConnection_AutoPick_SkipsVerticalFiberPort()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var (grating, first, second) = await GratingAndTwoStraightsAsync(session);
        var dispatcher = AgentBridgeTestStack.Dispatcher(
            new CreateConnectionTool(session.Services.GetRequiredService<IAiGridService>()));

        var (isError, text) = await CallAsync(dispatcher, "create_connection", Connect(grating, first));
        isError.ShouldBeFalse(text);
        text.ShouldContain($"'{grating}'.o1");

        var (onlyVerticalLeft, reason) = await CallAsync(dispatcher, "create_connection", Connect(grating, second));
        onlyVerticalLeft.ShouldBeTrue(reason);
        reason.ShouldContain("No available output pins");
        session.Main.Canvas.Connections.Count.ShouldBe(1);
    }

    [AvaloniaFact]
    public async Task BridgeCreateConnection_ExplicitVerticalPin_IsErrorWithReason()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var (grating, first, _) = await GratingAndTwoStraightsAsync(session);

        var (isError, text) = await CallAsync(session.Dispatcher, "create_connection", Connect(grating, first, "o2"));

        isError.ShouldBeTrue(text);
        text.ShouldNotBeNullOrWhiteSpace();
        session.Main.Canvas.Connections.ShouldBeEmpty();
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
