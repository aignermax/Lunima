using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Reproduces the authoring boundary after the temporary receiver-outline adaptation.</summary>
public class ChipletPowerBudgetAdaptedFixtureTests
{
    /// <summary>A geometrically contained receiver remains unowned and cannot be connected through MCP.</summary>
    [AvaloniaFact]
    public async Task EnlargedNativeReceiver_PlacementSucceedsButConnectionIsRefused()
    {
        var path = Path.Combine(Path.GetTempPath(), $"chiplet-budget-{Guid.NewGuid():N}.lun");
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        try
        {
            await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
            var identities = Identities(session);
            await Call(session, "save_design", new { path });
            var original = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            var adapted = original.DeepClone();
            var receiverData = adapted["Groups"]!.AsArray()
                .Single(g => g!["GroupDto"]!["GroupName"]!.GetValue<string>() == "Receiver Chiplet")!;
            receiverData["Die"]!["WidthMicrometers"].GetValue<double>().ShouldBe(230);
            receiverData["Die"]!["HeightMicrometers"].GetValue<double>().ShouldBe(69);
            receiverData["Die"]!["WidthMicrometers"] = 500;
            receiverData["Die"]!["HeightMicrometers"] = 300;
            await File.WriteAllTextAsync(path, adapted.ToJsonString());
            await Call(session, "open_design", new { path });
            Identities(session).ShouldBe(identities);

            var canvas = session.Main.Canvas;
            var receiver = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
                .Single(g => g.GroupName == "Receiver Chiplet");
            var outline = DieAssembly.OutlineOf(receiver);
            outline.Width.ShouldBe(500);
            outline.Height.ShouldBe(300);
            var connections = canvas.ConnectionManager.Connections.ToArray();
            connections.Length.ShouldBe(4);
            var link = connections.Single(c => c.IsCrossChipletFacetLink);
            var start = link.StartPin.GetAbsolutePosition();
            var end = link.EndPin.GetAbsolutePosition();
            start.ShouldBe((310d, 9.5d));
            end.ShouldBe(start);

            await Call(session, "place_component", new { type = "Photodetector", pdk = "Demo PDK", name = "budget_receiver",
                attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = 5 });
            var detector = canvas.Components.Single(c => c.Component.HumanReadableName == "budget_receiver").Component;
            detector.PhysicalX.ShouldBe(520);
            detector.PhysicalY.ShouldBeGreaterThanOrEqualTo(-25);
            (detector.PhysicalX + detector.WidthMicrometers).ShouldBeLessThanOrEqualTo(810);
            (detector.PhysicalY + detector.HeightMicrometers).ShouldBeLessThanOrEqualTo(275);
            receiver.ChildComponents.ShouldNotContain(detector);
            canvas.ConnectionManager.Connections.ShouldBe(connections);

            var refusal = await session.Catalog.InvokeAsync("create_connection", JsonSerializer.SerializeToElement(new
            {
                from_component = "Receiver Chiplet", from_pin = "b_wg_b0",
                to_component = "budget_receiver", to_pin = "in"
            }));
            refusal.IsError.ShouldBeTrue();
            refusal.Content[0].Text.ShouldBe("A waveguide cannot cross a die edge; link dies through edge couplers (link_dies).");
            canvas.ConnectionManager.Connections.ShouldBe(connections);
            link.StartPin.GetAbsolutePosition().ShouldBe(start);
            link.EndPin.GetAbsolutePosition().ShouldBe(end);
            var report = await Call(session, "power_budget", new { });
            report.GetProperty("paths").EnumerateArray().ShouldBeEmpty();
            report.GetProperty("weakest_path").ValueKind.ShouldBe(JsonValueKind.Null);

            // Restoring just the two dimensions must recover every original persisted field.
            receiverData["Die"]!["WidthMicrometers"] = 230;
            receiverData["Die"]!["HeightMicrometers"] = 69;
            JsonNode.DeepEquals(original, adapted).ShouldBeTrue();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static string[] Identities(HeadlessAgentSession session) =>
        SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Select(c => c.Identifier).Order().ToArray();

    private static async Task<JsonElement> Call(HeadlessAgentSession session, string tool, object arguments)
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonSerializer.SerializeToElement(arguments))
            .WaitAsync(TimeSpan.FromSeconds(60));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        using var document = JsonDocument.Parse(result.Content[0].Text!);
        return document.RootElement.Clone();
    }
}
