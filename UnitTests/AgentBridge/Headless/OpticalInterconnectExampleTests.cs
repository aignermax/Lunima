using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.AgentBridge.Headless;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// The shipped "Optical Interconnect - Chiplet Link" example end to end through the agent bridge:
/// it loads, passes the design checks, simulates with light at the detector and the
/// <c>link_analysis</c> tool reports a passing link with its margins and energy per bit.
/// </summary>
public class OpticalInterconnectExampleTests
{
    private const string ExampleFile = "Optical Interconnect - Chiplet Link.lun";
    private const string Detector = "rx_pd";

    /// <summary>
    /// 2 mW (3 dBm) laser; grating coupler 0.55² ≈ −5.2 dB, two edge couplers 0.7² each
    /// ≈ −3.1 dB, the balanced MZM in its on state and short waveguides under 1 dB: about
    /// −9 dBm at the detector, above the ≈ −14.5 dBm needed for 1e-12 at 25 Gb/s.
    /// </summary>
    private const double MinReceivedDbm = -11;
    private const double MaxReceivedDbm = -5;

    [AvaloniaFact]
    public async Task Example_LoadsCleanAndSimulates()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await ChipletBudgetFixture.Call(session, "load_example", new { name = ExampleFile });

        var checks = await ChipletBudgetFixture.Call(session, "validate_design", new { min_severity = "problem" });
        checks.GetProperty("total").GetInt32().ShouldBe(0, checks.ToString());
        var simulation = await ChipletBudgetFixture.Call(session, "simulate", new { });
        simulation.GetProperty("success").GetBoolean().ShouldBeTrue(simulation.ToString());
        simulation.GetProperty("injected_power_mw").GetDouble().ShouldBe(2.0, 1e-9, "the 2 mW datasheet laser is the only source");
    }

    [AvaloniaFact]
    public async Task LinkAnalysis_OnExample_PassesWithMarginAndEnergy()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await ChipletBudgetFixture.Call(session, "load_example", new { name = ExampleFile });

        var report = await ChipletBudgetFixture.Call(session, "link_analysis", new { });

        report.GetProperty("status").GetString().ShouldBe("pass", report.ToString());
        var receivers = report.GetProperty("receivers").EnumerateArray().ToList();
        receivers.Count.ShouldBe(1, "the pass-through edge couplers are not receivers");
        var receiver = receivers[0];
        receiver.GetProperty("receiver").GetString().ShouldBe(Detector);
        receiver.GetProperty("received_power_dbm").GetDouble().ShouldBeInRange(MinReceivedDbm, MaxReceivedDbm);
        receiver.GetProperty("target_ber_margin_db").GetDouble().ShouldBeGreaterThan(3);
        receiver.GetProperty("ber").GetDouble().ShouldBeLessThan(1e-12);
        receiver.GetProperty("required_launch_power_dbm").GetDouble().ShouldBeLessThan(3);
        receiver.GetProperty("paths").GetArrayLength().ShouldBe(2, "one simple path per modulator arm, itemized");
        var energy = receiver.GetProperty("energy");
        energy.GetProperty("source").GetString().ShouldBe("generic");
        energy.GetProperty("total_picojoules_per_bit").GetDouble().ShouldBe(2.0 / 0.1 / 25 + 1 + 20.0 / 25, 1e-9);
    }

    [AvaloniaFact]
    public async Task LinkAnalysis_WithCustomEnergyAndBadBitRate_LabelsOrRejects()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await ChipletBudgetFixture.Call(session, "load_example", new { name = ExampleFile });

        var custom = await ChipletBudgetFixture.Call(session, "link_analysis", new { receiver_power_w = 0.005 });
        custom.GetProperty("assumptions").GetProperty("energy_source").GetString().ShouldBe("custom");

        var rejected = await session.Catalog.InvokeAsync("link_analysis",
            JsonSerializer.SerializeToElement(new { bit_rate_hz = -1 }));
        rejected.IsError.ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task LinkTab_AfterOpeningTheExample_FollowsTheNewDocument()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var path = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), ExampleFile);
        (await vm.FileOperations.LoadDesignFromPathAsync(path)).ShouldBeTrue();

        var link = vm.BottomPanel.Analysis.Link;
        await link.RunLinkAnalysisCommand.ExecuteAsync(null);

        link.HasResult.ShouldBeTrue($"the Link tab must rebind to the opened design: '{link.StatusText}'");
        link.IsPassing.ShouldBeTrue(link.SummaryText);
        link.Rows.Single().Receiver.ShouldBe(Detector);
    }
}
