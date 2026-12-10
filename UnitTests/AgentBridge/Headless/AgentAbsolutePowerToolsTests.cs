using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// Absolute optical power through the agent tools: <c>simulate</c> reports mW and dBm next to
/// the normalized power, <c>set_light_source</c> sets the laser power, and the .lun keeps it.
/// </summary>
public class AgentAbsolutePowerToolsTests
{
    private const double DoublingInDb = 3.0103;

    [Avalonia.Headless.XUnit.AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoiseBudget_ReportsEveryOutputThroughRegisteredMcpTool(bool grouped)
    {
        await using var session = await Splitter();
        var receivers = session.Main.Canvas.Components.Where(c => c.IsLaserOff).Select(c => c.Component).ToArray();
        receivers[0].Photodetector = new(0.4, 12, -20, 10e9, 1e-12, 1550, "custom", "first receiver");
        receivers[1].Photodetector = new(0.9, 80, -20, 10e9, 1e-12, 1550, "custom", "second receiver");
        if (grouped)
            await Ok(session, "create_group", """{"component_ids":["in","split","a","b"],"name":"receivers"}""");
        var report = await Ok(session, "noise_budget", """{"bit_rate_hz":10000000000}""");
        var outputs = report.GetProperty("outputs").EnumerateArray().ToArray();
        outputs.Length.ShouldBe(2);
        foreach (var output in outputs)
        {
            var receiver = receivers.Single(c => c.Id == output.GetProperty("component_instance_id").GetGuid());
            output.GetProperty("detector").GetProperty("responsivityAmpsPerWatt").GetDouble()
                .ShouldBe(receiver.Photodetector!.ResponsivityAmpsPerWatt);
            output.GetProperty("detector").GetProperty("darkCurrentNa").GetDouble()
                .ShouldBe(receiver.Photodetector.DarkCurrentNa);
            var budget = output.GetProperty("budget");
            budget.GetProperty("snr").GetDouble().ShouldBeGreaterThan(0);
            budget.GetProperty("q_factor").GetDouble().ShouldBeGreaterThan(0);
            budget.GetProperty("ber").GetDouble().ShouldBeInRange(0, 0.5);
            foreach (var name in new[] { "shot_ampere", "thermal_ampere", "dark_current_ampere", "rin_ampere" })
                budget.GetProperty("mark").GetProperty(name).GetDouble().ShouldBeGreaterThan(0);
        }
    }

    /// <summary>Grouped sources must contribute to the simulated input-power balance.</summary>
    [AvaloniaFact]
    public async Task Simulate_ReportsGroupedSourcePower()
    {
        await using var session = await Splitter();
        await Ok(session, "set_light_source", """{"id":"in","power_mw":3.5}""");
        var sourceId = session.Main.Canvas.Components.Single(c => c.Name == "in").Component.Identifier;
        await Ok(session, "create_group", """{"component_ids":["in","split"],"name":"powered-group"}""");

        var report = await Ok(session, "simulate");

        var source = report.GetProperty("sources").EnumerateArray().ShouldHaveSingleItem();
        source.GetProperty("component").GetString().ShouldBe(sourceId);
        source.GetProperty("laser_power_mw").GetDouble().ShouldBe(3.5);
        source.GetProperty("power_mw").GetDouble().ShouldBe(3.5);
        source.GetProperty("power_dbm").GetDouble().ShouldBe(10 * Math.Log10(3.5), 1e-10);
        report.GetProperty("injected_power").GetDouble().ShouldBe(1.0);
        report.GetProperty("injected_power_mw").GetDouble().ShouldBe(3.5);
    }

    private static async Task<JsonElement> Ok(HeadlessAgentSession session, string tool, string args = "{}")
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonDocument.Parse(args).RootElement.Clone());
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return JsonDocument.Parse(result.Content[0].Text!).RootElement.Clone();
    }

    private static async Task<string> Fails(HeadlessAgentSession session, string tool, string args)
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonDocument.Parse(args).RootElement.Clone());
        result.IsError.ShouldBeTrue();
        return result.Content[0].Text!;
    }

    /// <summary>Input coupler → 1×2 splitter → two output couplers.</summary>
    private static async Task<HeadlessAgentSession> Splitter()
    {
        var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        await Ok(session, "place_component", """{"type":"Grating Coupler","pdk":"Demo PDK","x":0,"y":200,"name":"in"}""");
        await Ok(session, "place_component", """{"type":"1x2 MMI Splitter","x":300,"y":180,"name":"split"}""");
        await Ok(session, "place_component", """{"type":"Grating Coupler","pdk":"Demo PDK","x":700,"y":80,"rotation_deg":180,"name":"a"}""");
        await Ok(session, "place_component", """{"type":"Grating Coupler","pdk":"Demo PDK","x":700,"y":320,"rotation_deg":180,"name":"b"}""");
        await Ok(session, "create_connection", """{"from_component":"in","to_component":"split"}""");
        await Ok(session, "create_connection", """{"from_component":"split","from_pin":"out1","to_component":"a"}""");
        await Ok(session, "create_connection", """{"from_component":"split","from_pin":"out2","to_component":"b"}""");
        await Ok(session, "set_light_source", """{"id":"a","enabled":false}""");
        await Ok(session, "set_light_source", """{"id":"b","enabled":false}""");
        return session;
    }

    [AvaloniaFact]
    public async Task Simulate_ReportsAbsolutePowerPerOutput_ForTheDefaultOneMilliwattLaser()
    {
        await using var session = await Splitter();

        var report = await Ok(session, "simulate");

        var source = report.GetProperty("sources").EnumerateArray().Single();
        source.GetProperty("laser_power_mw").GetDouble().ShouldBe(1.0);
        source.GetProperty("power_mw").GetDouble().ShouldBe(1.0);
        source.GetProperty("power_dbm").GetDouble().ShouldBe(0.0);
        report.GetProperty("injected_power_mw").GetDouble().ShouldBe(1.0);
        var outputs = report.GetProperty("outputs").EnumerateArray().ToList();
        outputs.Count.ShouldBe(2);
        foreach (var output in outputs)
        {
            output.GetProperty("power").GetDouble().ShouldBeGreaterThan(0.01, "light reaches every output");
            output.GetProperty("powerMw").GetDouble().ShouldBe(output.GetProperty("power").GetDouble(), 1e-8);
            output.GetProperty("powerDbm").GetDouble().ShouldBe(output.GetProperty("power_db").GetDouble(), 0.01);
        }
    }

    [AvaloniaFact]
    public async Task SetLightSource_PowerMw_ScalesTheAbsoluteOutputs_AndLeavesTheNormalizedOnes()
    {
        await using var session = await Splitter();
        var normalized = OutputPowers(await Ok(session, "simulate"), "power");

        var configured = await Ok(session, "set_light_source", """{"id":"in","power_mw":2}""");
        var report = await Ok(session, "simulate");

        configured.GetProperty("power_mw").GetDouble().ShouldBe(2.0);
        OutputPowers(report, "power").ShouldBe(normalized);
        var absolute = OutputPowers(report, "powerMw");
        var dbm = OutputPowers(report, "powerDbm");
        foreach (var (name, power) in normalized)
        {
            absolute[name].ShouldBe(2 * power, 1e-7);
            dbm[name].ShouldBe(SimulationReportDb(power) + DoublingInDb, 0.02);
        }
        report.GetProperty("injected_power_mw").GetDouble().ShouldBe(2.0);
    }

    [AvaloniaFact]
    public async Task SetLightSource_RejectsUnphysicalLaserPower()
    {
        await using var session = await Splitter();

        (await Fails(session, "set_light_source", """{"id":"in","power_mw":-1}""")).ShouldContain("power_mw");
        var described = await Ok(session, "get_component", """{"id":"in"}""");
        described.GetProperty("light_source").GetProperty("power_mw").GetDouble().ShouldBe(1.0);
    }

    [Avalonia.Headless.XUnit.AvaloniaTheory]
    [InlineData(0.0)]
    [InlineData(1e-12)]
    [InlineData(5000.0)]
    public async Task Simulate_ReportsZeroAndSmallPowersWithoutAnInventedFloorOrLimit(double laserPowerMw)
    {
        await using var session = await Splitter();
        var baseline = OutputPowers(await Ok(session, "simulate"), "powerMw");
        await Ok(session, "set_light_source", JsonSerializer.Serialize(new { id = "in", power_mw = laserPowerMw }));

        var report = await Ok(session, "simulate");

        foreach (var output in report.GetProperty("outputs").EnumerateArray())
        {
            var expected = baseline[output.GetProperty("name").GetString()!] * laserPowerMw;
            var actual = output.GetProperty("powerMw").GetDouble();
            actual.ShouldBe(expected, Math.Max(expected * 1e-12, double.Epsilon));
            if (laserPowerMw == 0)
                output.GetProperty("powerDbm").ValueKind.ShouldBe(JsonValueKind.Null);
            else
                output.GetProperty("powerDbm").GetDouble().ShouldBe(10 * Math.Log10(actual), 1e-10);
        }
    }

    [AvaloniaFact]
    public async Task LunRoundTrip_KeepsTheLaserPower_AndDefaultDesignsSaveUnchanged()
    {
        var defaultFile = Path.Combine(Path.GetTempPath(), $"abs-power-default-{Guid.NewGuid():N}.lun");
        var poweredFile = Path.Combine(Path.GetTempPath(), $"abs-power-{Guid.NewGuid():N}.lun");
        try
        {
            await using (var session = await Splitter())
            {
                await session.SaveDesignAsync(defaultFile);
                await Ok(session, "set_light_source", """{"id":"in","power_mw":2.5}""");
                await session.SaveDesignAsync(poweredFile);
            }
            File.ReadAllText(defaultFile).ShouldNotContain("LaserOutputPowerMw");
            File.ReadAllText(poweredFile).ShouldContain("LaserOutputPowerMw");

            await using var reopened = HeadlessAgentSession.Create(TextWriter.Null);
            await reopened.OpenDesignAsync(poweredFile);

            var described = await Ok(reopened, "get_component", """{"id":"in"}""");
            described.GetProperty("light_source").GetProperty("power_mw").GetDouble().ShouldBe(2.5);
            var report = await Ok(reopened, "simulate");
            report.GetProperty("injected_power_mw").GetDouble().ShouldBe(2.5);
        }
        finally
        {
            File.Delete(defaultFile);
            File.Delete(poweredFile);
        }
    }

    [AvaloniaFact]
    public async Task LunSavedBeforeAbsolutePower_LoadsWithOneMilliwattLasers()
    {
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        var path = Path.Combine(examples, "Mach-Zehnder Interferometer.lun");
        File.ReadAllText(path).ShouldNotContain("LaserOutputPowerMw", customMessage: "a file from before the change");
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);

        await session.OpenDesignAsync(path);

        var lasers = session.Main.Canvas.Components.Where(c => c.LaserConfig != null).ToList();
        lasers.ShouldNotBeEmpty();
        lasers.ShouldAllBe(c => c.LaserConfig!.OutputPowerMw == 1.0);
        var report = await Ok(session, "simulate");
        report.GetProperty("outputs").EnumerateArray()
            .ShouldAllBe(o => Math.Abs(o.GetProperty("powerMw").GetDouble() - o.GetProperty("power").GetDouble()) < 1e-8);
    }

    private static Dictionary<string, double> OutputPowers(JsonElement report, string property) =>
        report.GetProperty("outputs").EnumerateArray()
            .ToDictionary(o => o.GetProperty("name").GetString()!, o => o.GetProperty(property).GetDouble());

    private static double SimulationReportDb(double linear) =>
        CAP.Avalonia.Services.AgentBridge.Tools.Analysis.SimulationReport.Db(linear);
}
