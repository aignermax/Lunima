using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Diagnostics;
using CAP_Core.Analysis;
using CAP_Core.Components.Connections;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Exercises the shipped optical circuit through the registered budget and persistence tools.</summary>
public class ChipletPowerBudgetJourneyTests
{
    private const double Tolerance = 1e-9;
    private const double LateralOffsetMicrometers = 1.5;
    // Synthetic headroom criterion with the generic -20 dBm receiver; not a hardware specification.
    private const double RequiredMarginDb = 10;

    /// <summary>The uninstrumented logic example cannot establish a passing receiver budget.</summary>
    [AvaloniaFact]
    public async Task LogicExampleWithoutReceiversReportsNoPathsOrWeakestReceiver()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "load_example", new { name = "Logic Gate Across Two Chiplets.lun" });
        var leaves = SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Where(c => c is not CAP_Core.Components.Core.ComponentGroup);
        foreach (var component in leaves)
            foreach (var matrix in component.WaveLengthToSMatrixMap.Values)
                matrix.NonLinearConnections.Values.ShouldNotContain(c => c.IsInnerLoopFunction);
        var report = await Call(session, "power_budget", new { });
        Paths(report).ShouldBeEmpty();
        report.GetProperty("weakest_path").ValueKind.ShouldBe(JsonValueKind.Null);
        report.GetProperty("warnings").EnumerateArray().Select(w => w.GetString())
            .ShouldContain("No source-to-receiver path above the transmission floor was found.");
    }

    /// <summary>Physical alignment and launch power must survive the complete budget and persistence journey.</summary>
    [AvaloniaFact]
    public async Task MisalignAlignAttenuateAndReloadPreserveHonestPathBudgets()
    {
        var saved = Path.Combine(Path.GetTempPath(), $"chiplet-budget-{Guid.NewGuid():N}.lun");
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null);
            await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
            await Call(session, "place_component", new
            {
                type = "Photodetector", pdk = "Demo PDK", name = "budget_receiver",
                attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = 5
            });
            SetSourcePower(session, 1);
            var link = session.Main.Canvas.ConnectionManager.Connections.Single(w => w.IsCrossChipletFacetLink);
            var baseline = await Budget(session, link);
            var paths = Paths(baseline);
            paths.ShouldNotBeEmpty();
            paths.Values.ShouldContain(p => CrossesLink(p));
            paths.Values.ShouldContain(p => !CrossesLink(p));
            foreach (var path in paths.Values) Number(path, "launch_power_dbm").ShouldBe(0, Tolerance);
            paths.Values.ShouldAllBe(p => p.GetProperty("status").GetString() == "pass");

            ChipletInterfaceChecker.TryGetFacet(link.EndPin, out var end).ShouldBeTrue();
            var originalLoss = LinkLoss(link, paths.Values.First());
            await Call(session, "move_component", new { id = end.Chiplet.Identifier, dy = LateralOffsetMicrometers });
            var shifted = await Budget(session, link);
            var extraLoss = LinkLoss(link, paths.Values.First()) - originalLoss;
            extraLoss.ShouldBeGreaterThan(0);
            AssertDelta(baseline, shifted, path => CrossesLink(path) ? extraLoss : 0, 0);

            // Align has no agent tool; exercise the same undoable fix used by Design Checks.
            var align = new ChipletAlignmentService(session.Main.Canvas,
                session.Services.GetRequiredService<CommandManager>());
            align.TryAlign(link, Number(paths.Values.First(), "wavelength_nm")).ShouldBeNull();
            await session.Main.Canvas.RecalculateRoutesAsync();
            var aligned = await Budget(session, link);
            AssertDelta(baseline, aligned, _ => 0, 0);

            SetSourcePower(session, 0.1);
            var attenuated = await Budget(session, link);
            AssertDelta(aligned, attenuated, _ => 0, -10);
            Paths(attenuated).Values.ShouldContain(p => p.GetProperty("status").GetString() == "fail");
            AssertWeakest(attenuated);

            await Call(session, "save_design", new { path = saved });
            await using var reloaded = HeadlessAgentSession.Create(TextWriter.Null);
            await Call(reloaded, "open_design", new { path = saved });
            var reloadedLink = reloaded.Main.Canvas.ConnectionManager.Connections.Single(w => w.IsCrossChipletFacetLink);
            var restored = await Budget(reloaded, reloadedLink);
            AssertDelta(attenuated, restored, _ => 0, 0);
            CanonicalReport(restored).ShouldBe(CanonicalReport(attenuated));
        }
        finally { if (File.Exists(saved)) File.Delete(saved); }
    }

    private static void SetSourcePower(HeadlessAgentSession session, double milliwatts)
    {
        // Nested group sources are not addressable by set_light_source; use their persisted model setting.
        var sources = SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Where(SimulationService.IsLightSource).ToArray();
        sources.ShouldNotBeEmpty();
        foreach (var source in sources)
        {
            source.LaserEnabled.ShouldBeTrue();
            source.LaserOutputPowerMw = milliwatts;
        }
    }

    private static async Task<JsonElement> Budget(HeadlessAgentSession session, WaveguideConnection link)
    {
        var report = await Call(session, "power_budget", new { required_margin_db = RequiredMarginDb });
        Number(report, "required_margin_db").ShouldBe(RequiredMarginDb);
        Paths(report).ShouldNotBeEmpty(
            "The instrumented chiplet example must expose source-to-receiver paths. Report: " + report.GetRawText());
        foreach (var path in Paths(report).Values)
        {
            var lines = path.GetProperty("breakdown").EnumerateArray().ToArray();
            lines.Sum(line => Number(line, "loss_db")).ShouldBe(Number(path, "total_loss_db"), Tolerance);
            Number(path, "received_power_dbm").ShouldBe(Number(path, "launch_power_dbm") - Number(path, "total_loss_db"), Tolerance);
            Number(path, "margin_db").ShouldBe(Number(path, "received_power_dbm") -
                Number(path.GetProperty("sensitivity"), "sensitivityDbm"), Tolerance);
            path.GetProperty("status").GetString().ShouldBe(Number(path, "margin_db") >= Number(report, "required_margin_db") ? "pass" : "fail");
            if (CrossesLink(path))
            {
                var contribution = lines.Where(IsLink).ShouldHaveSingleItem();
                contribution.GetProperty("element_id").GetGuid().ShouldBe(link.Id);
                Number(contribution, "loss_db").ShouldBe(LinkLoss(link, path), Tolerance);
            }
        }
        var summary = report.GetProperty("link_breakdown").EnumerateArray().ShouldHaveSingleItem();
        Number(summary.GetProperty("contribution"), "loss_db").ShouldBe(LinkLoss(link, summary), Tolerance);
        AssertWeakest(report);
        return report;
    }

    private static void AssertDelta(JsonElement before, JsonElement after, Func<JsonElement, double> extraLoss, double launchDelta)
    {
        var previous = Paths(before);
        var current = Paths(after);
        current.Keys.ShouldBe(previous.Keys, ignoreOrder: true);
        foreach (var (key, path) in previous)
        {
            var changed = current[key];
            Number(changed, "total_loss_db").ShouldBe(Number(path, "total_loss_db") + extraLoss(path), Tolerance);
            Number(changed, "launch_power_dbm").ShouldBe(Number(path, "launch_power_dbm") + launchDelta, Tolerance);
            Number(changed, "margin_db").ShouldBe(Number(path, "margin_db") + launchDelta - extraLoss(path), Tolerance);
        }
    }

    private static void AssertWeakest(JsonElement report)
    {
        var paths = Paths(report);
        var weakest = report.GetProperty("weakest_path");
        Number(weakest, "margin_db").ShouldBe(paths.Values.Min(p => Number(p, "margin_db")), Tolerance);
        weakest.GetProperty("detector").GetString().ShouldNotBeNullOrWhiteSpace();
        weakest.GetRawText().ShouldBe(paths[PathKey(weakest)].GetRawText());
    }

    private static Dictionary<string, JsonElement> Paths(JsonElement report) =>
        report.GetProperty("paths").EnumerateArray().ToDictionary(PathKey);

    private static string PathKey(JsonElement path) =>
        string.Join("|", path.GetProperty("source"), path.GetProperty("detector"), path.GetProperty("wavelength_nm"),
            string.Join(";", path.GetProperty("breakdown").EnumerateArray().Select(line =>
                $"{line.GetProperty("kind")}:{line.GetProperty("element")}")));

    private static bool IsLink(JsonElement line) => line.GetProperty("kind").GetString() == "chiplet_link";
    private static bool CrossesLink(JsonElement path) => path.GetProperty("breakdown").EnumerateArray().Any(IsLink);
    private static double Number(JsonElement value, string name) => value.GetProperty(name).GetDouble();
    private static double LinkLoss(WaveguideConnection link, JsonElement path) =>
        -20 * Math.Log10(ChipletEdgeCouplerCoupling.FieldFactor(link, Number(path, "wavelength_nm")));

    private static string CanonicalReport(JsonElement report)
    {
        var node = JsonNode.Parse(report.GetRawText())!;
        RemoveRuntimeIds(node);
        var paths = node["paths"]!.AsArray();
        var sorted = paths.Select(p => p!.ToJsonString()).Order(StringComparer.Ordinal).ToArray();
        paths.Clear();
        foreach (var path in sorted) paths.Add(JsonNode.Parse(path));
        return node.ToJsonString();
    }

    private static void RemoveRuntimeIds(JsonNode node)
    {
        // Native loading regenerates connection GUIDs and path enumeration IDs are not persistent identity.
        if (node is JsonObject obj)
        {
            obj.Remove("id");
            obj.Remove("element_id");
            foreach (var child in obj.Select(p => p.Value).OfType<JsonNode>()) RemoveRuntimeIds(child);
        }
        else if (node is JsonArray array)
            foreach (var child in array.OfType<JsonNode>()) RemoveRuntimeIds(child);
    }

    private static async Task<JsonElement> Call(HeadlessAgentSession session, string tool, object arguments)
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonSerializer.SerializeToElement(arguments))
            .WaitAsync(TimeSpan.FromSeconds(60));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        using var document = JsonDocument.Parse(result.Content[0].Text!);
        return document.RootElement.Clone();
    }
}
