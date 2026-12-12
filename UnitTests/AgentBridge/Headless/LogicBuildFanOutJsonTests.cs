using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Logic;
using CAP_Core.Analysis.LogicAnalysis;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// <c>logic_build</c> reports fan-out sites as structured JSON an agent can read, not as the
/// C# record text of <see cref="LogicFanOutWarning"/>.
/// </summary>
public class LogicBuildFanOutJsonTests
{
    private const string RecordTextMarker = "System.Collections";

    [AvaloniaFact]
    public async Task LogicBuild_HalfAdder_ReportsEachAddendFanOutAsStructuredBranches()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(examples, "Logic Gate Half Adder.lun"));

        var result = await session.Catalog.InvokeAsync("logic_build", JsonDocument.Parse("{}").RootElement.Clone());

        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var text = result.Content[0].Text!;
        text.ShouldNotContain(RecordTextMarker);
        var warnings = JsonDocument.Parse(text).RootElement.GetProperty("fan_out_warnings").EnumerateArray().ToList();
        warnings.Count.ShouldBe(2, "the half adder's addends A and B each fan out");
        foreach (var warning in warnings)
        {
            warning.ValueKind.ShouldBe(JsonValueKind.Object);
            warning.GetProperty("is_network_input").GetBoolean().ShouldBeTrue();
            var branches = warning.GetProperty("branches").EnumerateArray().ToList();
            branches.Count.ShouldBe(warning.GetProperty("load_count").GetInt32());
            branches.ShouldAllBe(b => b.GetProperty("load").GetString()!.Contains('.'));
            warning.GetProperty("split_loss_db").GetDouble().ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public void FanOutWarning_LinkWithoutLight_SerializesInfiniteLossAsNull()
    {
        var branch = new FanOutBranchLevel("G2.A", Threshold: 0.5, ReadsAsOne: false);
        var dark = new LogicFanOutWarning("G1.Y", IsNetworkInputSignal: false, LoadCount: 1,
            LoadNames: new[] { "G2.A" },
            Levels: new FanOutLevelReport(1.0, 0.0, double.PositiveInfinity, new[] { branch }),
            LinkDisplayName: "chiplet link");

        var json = AgentToolResult.Json(LogicDescriber.FanOutWarning(dark)).Content[0].Text!;

        var root = JsonDocument.Parse(json).RootElement;
        root.GetProperty("split_loss_db").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("link").GetString().ShouldBe("chiplet link");
        root.GetProperty("branches")[0].GetProperty("reads_as_one").GetBoolean().ShouldBeFalse();
    }
}
