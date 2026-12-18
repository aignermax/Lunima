using System.Text;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// Golden Nazca scripts (<c>UnitTests/Export/LayoutPlan/NazcaGolden</c>) of every bundled example, the connections test design and two imported
/// GDS layouts, recorded before the layout export plan replaced the exporters' own per-connection
/// decisions. The script (plus the skipped/unresolved/warning reports) must stay byte-identical:
/// the plan is a refactoring for Nazca, not a behaviour change.
/// </summary>
public class NazcaExampleGoldenScriptTests
{
    /// <summary>Golden name and the design it is exported from.</summary>
    public static TheoryData<string> Designs => ExportGoldenScripts.Designs;

    [AvaloniaTheory]
    [MemberData(nameof(Designs))]
    public Task NazcaScript_MatchesRecordedGolden(string design) =>
        ExportGoldenScripts.AssertMatchesGolden(design, "NazcaGolden", ".py.golden", Export);

    private static string Export(HeadlessAgentSession session, string design)
    {
        var exporter = session.Services.GetRequiredService<SimpleNazcaExporter>();
        var main = session.Main;
        var metal = main.FileOperations.MetalRoutingSpecProvider?.Invoke();
        var skipped = new List<string>();
        var unresolved = new List<string>();
        var warnings = new List<string>();
        var script = ExportGoldenScripts.Split(design).Kind == "die0"
            ? exporter.ExportAssembly(main.Canvas, main.Canvas.Dies.RootDies.First(), metal, skipped, main.LeftPanel.AllTemplates, warnings)
            : exporter.Export(main.Canvas, metalSpec: metal, skippedConnections: skipped, unresolvedCrossings: unresolved,
                library: main.LeftPanel.AllTemplates, exportWarnings: warnings, designName: "golden");
        var sb = new StringBuilder(script);
        sb.AppendLine("# --- report ---");
        foreach (var line in skipped) sb.AppendLine("# skipped: " + line);
        foreach (var line in unresolved) sb.AppendLine("# unresolved: " + line);
        foreach (var line in warnings) sb.AppendLine("# warning: " + line);
        return sb.ToString();
    }
}
