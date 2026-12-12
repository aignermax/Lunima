using System.Numerics;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Analysis;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using CAP_Core.Components.FormulaReading;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Stage-2 acceptance through the production registry and unchanged example loader.</summary>
public sealed class CascadeCheckToolTests
{
    /// <summary>The adapter must preserve the core verdict for the identical explicit experiment.</summary>
    [AvaloniaFact]
    public async Task ShippedFullAdderMatchesCoreForExplicitExperiment()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        var opened = await session.Catalog.InvokeAsync("open_design", JsonSerializer.SerializeToElement(new
            { path = Path.Combine(directory, "Logic Gate Full Adder.lun") }));
        opened.IsError.ShouldBeFalse(opened.Content[0].Text);
        var canvas = session.Main.Canvas;
        var snapshot = PassiveLogicReportSnapshot.Capture(canvas.Components.Select(vm => vm.Component).ToArray(),
            canvas.ConnectionManager.Connections.ToArray(), 1550);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(pin => pin, _ => new PassiveLogicLaunch(
            new(Complex.Zero, "Test: dark low."), new(new Complex(0.5, 0), "Test: 0.25 mW high, phase zero.")));
        var biases = snapshot.BiasInputs.ToDictionary(pin => pin, _ => new ReportValue<Complex>(Complex.One, "Test: 1 mW bias, phase zero."));
        var core = await snapshot.EvaluateAsync(snapshot.AllCombinations(64), launches, biases, new(2, "Test: 2 mW reference."));
        var result = await Call(session, """{"wavelength_nm":1550,"input_power_mw":0.25,"bias_power_mw":1,"reference_power_mw":2}""");
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        report.GetProperty("first_failure_depth").GetProperty("value").GetInt32().ShouldBe(core.FirstFailureDepth!.Value);
        report.GetProperty("weakest_output").GetProperty("gate_id").GetString().ShouldBe(core.WeakestOutput.GateId);
        report.GetProperty("weakest_output").GetProperty("pin_name").GetString().ShouldBe(core.WeakestOutput.PinName);
        Margin(report.GetProperty("weakest_margin_db"), core.WeakestMarginDb.Value);
        report.GetProperty("evaluated_combinations").GetProperty("value").GetInt32().ShouldBe(8);
        report.GetProperty("possible_combinations").GetProperty("value").GetString().ShouldBe(core.PossibleCombinations.Value.ToString());
        report.GetProperty("exhaustive").GetBoolean().ShouldBe(core.Exhaustive);
        report.GetProperty("reference_power_milliwatts").GetProperty("value").GetDouble().ShouldBe(2);
        var outputs = report.GetProperty("outputs").EnumerateArray().ToArray();
        outputs.Length.ShouldBe(core.Outputs.Length);
        foreach (var output in core.Outputs)
        {
            var actual = outputs.Single(o => o.GetProperty("pin").GetProperty("gate_id").GetString() == output.Pin.GateId &&
                o.GetProperty("pin").GetProperty("pin_name").GetString() == output.Pin.PinName);
            actual.GetProperty("depth").GetProperty("value").GetInt32().ShouldBe(output.Depth.Value);
            actual.GetProperty("dominant_cause").GetString().ShouldBe(output.DominantCause);
            foreach (var (name, level) in new[] { ("zero", output.Zero), ("one", output.One) })
            {
                if (level == null) actual.GetProperty(name).ValueKind.ShouldBe(JsonValueKind.Null);
                else Margin(actual.GetProperty(name).GetProperty("worst_margin_db"), level.WorstMarginDb.Value);
            }
        }
        report.GetProperty("primary_inputs").GetArrayLength().ShouldBe(snapshot.PrimarySignals.Count);
        report.GetProperty("biases").GetArrayLength().ShouldBe(snapshot.BiasInputs.Length);
    }

    /// <summary>Real zero powers and absent expected classes must remain distinguishable in JSON.</summary>
    [AvaloniaFact]
    public async Task ZeroPowerAndAbsentClassesAreExplicit()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Main.Canvas.Components.Clear();
        var gate = Gate("G", 1);
        session.Main.Canvas.Components.Add(new ComponentViewModel(gate));
        var result = await Call(session, """{"input_power_mw":0}""");
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        Margin(report.GetProperty("weakest_margin_db"), double.NegativeInfinity);
        var output = report.GetProperty("outputs")[0];
        Margin(output.GetProperty("zero").GetProperty("worst_margin_db"), double.PositiveInfinity);
        output.GetProperty("one").GetProperty("minimum_milliwatts").GetProperty("value").GetDouble().ShouldBe(0);

        var snapshot = PassiveLogicReportSnapshot.Capture([gate], [], 1550);
        var sampled = await Run(snapshot, vectors: [snapshot.AllCombinations(2)[0]]);
        result = CascadeCheckFormatter.Format(sampled);
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        report.GetProperty("outputs")[0].GetProperty("one").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    /// <summary>Threshold equality is serialized as finite zero, never missing or infinite.</summary>
    [AvaloniaFact]
    public async Task PerPortLaunchOverridePreservesExactZeroMargin()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Main.Canvas.Components.Clear();
        session.Main.Canvas.Components.Add(new ComponentViewModel(Gate("G", 1, 0.5)));
        var result = await Call(session, """{"input_power_mw":0,"reference_power_mw":2,"primary_inputs":[{"gate_id":"G","pin_name":"X","power_mw":1}]}""");
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        Margin(report.GetProperty("weakest_margin_db"), 0);
        report.GetProperty("first_failure_depth").ValueKind.ShouldBe(JsonValueKind.Null);
        report.GetProperty("primary_inputs")[0].GetProperty("one").GetProperty("power_milliwatts").GetDouble().ShouldBe(1);
    }

    /// <summary>Unsupported physical models return typed tool errors, without partial report content.</summary>
    [AvaloniaFact]
    public async Task RegistersAndNonlinearModelsReturnToolErrors()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Main.Canvas.Components.Clear();
        var gate = Gate("G", 1);
        session.Main.Canvas.Components.Add(new ComponentViewModel(gate));
        gate.TruthTablePinAssignment!.IsRegister = true;
        var result = await Call(session);
        result.IsError.ShouldBeTrue();
        result.Content[0].Text!.ShouldContain("Registers");
        gate.TruthTablePinAssignment.IsRegister = false;
        var component = gate.ChildComponents.Single();
        var input = component.PhysicalPins[0].LogicalPin.IDInFlow;
        component.WaveLengthToSMatrixMap[1550].NonLinearConnections.Add(
            (input, component.PhysicalPins[1].LogicalPin.IDOutFlow),
            new ConnectionFunction(_ => throw new Exception("Live nonlinear delegate executed"), "PIN1", [input], false));
        result = await Call(session);
        result.IsError.ShouldBeTrue();
        result.Content[0].Text!.ShouldContain("nonlinear");
    }

    /// <summary>Retiring the owning document cancels work and never publishes a successful partial verdict.</summary>
    [AvaloniaFact]
    public async Task DocumentCancellationReturnsToolError()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Main.Canvas.Components.Clear();
        session.Main.Canvas.Components.Add(new ComponentViewModel(Gate("G", 1)));
        var running = Call(session);
        running.IsCompleted.ShouldBeFalse();
        var retiring = session.Main.Canvas.Document.RetireAsync();
        var result = await running.WaitAsync(TimeSpan.FromSeconds(30));
        await retiring.WaitAsync(TimeSpan.FromSeconds(30));
        result.IsError.ShouldBeTrue();
        result.Content[0].Text!.ShouldContain("cascade_check");
    }

    /// <summary>No unknown, nonfinite or unbounded experiment silently falls back to defaults.</summary>
    [AvaloniaFact]
    public async Task InvalidArgumentsAndExcessiveCoverageReturnErrors()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        foreach (var args in new[] { "{\"wavelength_nm\":1.5}", "{\"input_power_mw\":-1}", "{\"input_power_mw\":1e999}",
                     "{\"reference_power_mw\":0}", "{\"receiver\":{}}", "{\"bias_power_mw\":\"1\"}", "{\"input_power_mw\":1,\"input_power_mw\":2}",
                     "{\"primary_inputs\":[{\"gate_id\":\"missing\",\"pin_name\":\"X\",\"power_mw\":1}]}" })
            (await Call(session, args)).IsError.ShouldBeTrue();
        session.Main.Canvas.Components.Clear();
        for (var index = 0; index < 7; index++) session.Main.Canvas.Components.Add(new ComponentViewModel(Gate($"G{index}", 1)));
        var bounded = await Call(session);
        bounded.IsError.ShouldBeTrue();
        bounded.Content[0].Text!.ShouldContain("bound");
    }

    /// <summary>Oversized reports fail atomically instead of silently omitting ports or margins.</summary>
    [AvaloniaFact]
    public async Task OversizedResponseAndEmptyDesignReturnToolErrors()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Main.Canvas.Components.Clear();
        (await Call(session)).IsError.ShouldBeTrue();
        session.Main.Canvas.Components.Add(new ComponentViewModel(Gate(new string('G', 180000), 1)));
        var result = await Call(session);
        result.IsError.ShouldBeTrue();
        result.Content[0].Text!.ShouldContain("exceeds 512000");
    }

    private static Task<AgentToolResult> Call(HeadlessAgentSession session, string args = "{}") =>
        session.Catalog.InvokeAsync("cascade_check", JsonDocument.Parse(args).RootElement.Clone());

    private static void Margin(JsonElement actual, double expected)
    {
        actual.GetProperty("source").GetString().ShouldBe("generic");
        actual.GetProperty("assumption").GetString().ShouldNotBeNullOrWhiteSpace();
        if (double.IsFinite(expected))
        {
            actual.GetProperty("state").GetString().ShouldBe("finite");
            actual.GetProperty("value").GetDouble().ShouldBe(expected, 1e-10);
        }
        else
        {
            actual.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.Null);
            actual.GetProperty("state").GetString().ShouldBe(expected > 0 ? "positive_infinity" : "negative_infinity");
        }
    }
}
