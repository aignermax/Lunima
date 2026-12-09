using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.Components.Core;
using Shouldly;

namespace UnitTests.AgentBridge.Headless;

internal static class ChipletBudgetFixture
{
    internal const double RequiredMarginDb = 3;
    private static readonly JsonSerializerOptions ReportOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal static async Task Prepare(HeadlessAgentSession session, string path)
    {
        await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
        var identities = Identities(session);
        await Call(session, "save_design", new { path });
        var original = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        var adapted = original.DeepClone();
        var receiver = adapted["Groups"]!.AsArray()
            .Single(g => g!["GroupDto"]!["GroupName"]!.GetValue<string>() == "Receiver Chiplet")!;
        receiver["Die"]!["WidthMicrometers"]!.GetValue<double>().ShouldBe(230);
        receiver["Die"]!["HeightMicrometers"]!.GetValue<double>().ShouldBe(69);
        receiver["Die"]!["WidthMicrometers"] = 500;
        receiver["Die"]!["HeightMicrometers"] = 300;
        await File.WriteAllTextAsync(path, adapted.ToJsonString());
        receiver["Die"]!["WidthMicrometers"] = 230;
        receiver["Die"]!["HeightMicrometers"] = 69;
        JsonNode.DeepEquals(original, adapted).ShouldBeTrue();
        await Call(session, "open_design", new { path });
        Identities(session).ShouldBe(identities);
    }

    internal static async Task SetSourcePower(HeadlessAgentSession session, string path, double milliwatts)
    {
        var sources = SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Where(SimulationService.IsLightSource).Select(c => c.Identifier).ToHashSet();
        sources.Count.ShouldBe(4);
        await Call(session, "save_design", new { path, overwrite = true });
        var document = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        var updated = 0;
        foreach (var group in document["Groups"]!.AsArray())
        foreach (var child in group!["ChildComponents"]!.AsArray())
        {
            if (!sources.Contains(child!["Identifier"]!.GetValue<string>())) continue;
            child["LaserOutputPowerMw"] = milliwatts;
            child["LaserPower"] = 1;
            updated++;
        }
        updated.ShouldBe(sources.Count);
        await File.WriteAllTextAsync(path, document.ToJsonString());
        await Call(session, "open_design", new { path });
        SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Where(SimulationService.IsLightSource).ShouldAllBe(c => c.LaserOutputPowerMw == milliwatts && c.LaserEnabled);
    }

    internal static string[] Identities(HeadlessAgentSession session) =>
        SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Select(c => $"{c.Identifier}:{(c is ComponentGroup ? null : c.Id.ToString())}:{(c.ParentGroup as ComponentGroup)?.Identifier}").Order().ToArray();

    internal static string[] Endpoints(HeadlessAgentSession session) =>
        session.Main.Canvas.ConnectionManager.Connections.Select(c =>
            $"{c.StartPin.ParentComponent.Id}:{c.StartPin.Name}->{c.EndPin.ParentComponent.Id}:{c.EndPin.Name}").Order().ToArray();

    internal static async Task<PowerBudgetReport> Budget(HeadlessAgentSession session) =>
        (await Call(session, "power_budget", new { required_margin_db = RequiredMarginDb }))
        .Deserialize<PowerBudgetReport>(ReportOptions)!;

    internal static async Task<JsonElement> Call(HeadlessAgentSession session, string tool, object arguments)
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonSerializer.SerializeToElement(arguments))
            .WaitAsync(TimeSpan.FromSeconds(60));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        using var document = JsonDocument.Parse(result.Content[0].Text!);
        return document.RootElement.Clone();
    }
}
