using System.Text;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.GdsFactoryExport;
using Xunit;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// Golden gdsfactory scripts (<c>UnitTests/Export/LayoutPlan/GdsFactoryGolden</c>) of the bundled
/// designs, recorded before the gdsfactory exporter took its per-connection decisions from the shared
/// layout export plan. The script plus the skipped/unresolved reports must stay byte-identical.
/// </summary>
public class GdsFactoryExampleGoldenScriptTests
{
    /// <summary>Every golden design except the die-only export, which gdsfactory does not have.</summary>
    public static TheoryData<string> Designs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var row in ExportGoldenScripts.Designs)
            {
                var design = (string)row[0];
                if (ExportGoldenScripts.Split(design).Kind != "die0")
                    data.Add(design);
            }
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Designs))]
    public Task GdsFactoryScript_MatchesRecordedGolden(string design) =>
        ExportGoldenScripts.AssertMatchesGolden(design, "GdsFactoryGolden", ".gf.py.golden", Export);

    private static string Export(HeadlessAgentSession session, string design)
    {
        var main = session.Main;
        var skipped = new List<string>();
        var unresolved = new List<string>();
        var script = new GdsFactoryExporter().Export(main.Canvas,
            new GdsFactoryExportOptions(GdsFactoryComponentMode.StandaloneStubs),
            main.FileOperations.MetalRoutingSpecProvider?.Invoke(),
            skippedConnections: skipped, unresolvedCrossings: unresolved);
        var sb = new StringBuilder(script);
        sb.AppendLine("# --- report ---");
        foreach (var line in skipped) sb.AppendLine("# skipped: " + line);
        foreach (var line in unresolved) sb.AppendLine("# unresolved: " + line);
        return sb.ToString();
    }
}
