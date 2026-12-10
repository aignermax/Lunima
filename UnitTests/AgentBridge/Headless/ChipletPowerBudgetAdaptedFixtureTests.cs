using System.IO;
using System.Text.Json;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Diagnostics;
using CAP_Core.Components.Core;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Exercises the approved hybrid MCP/service budget journey on a temporary native design.</summary>
public class ChipletPowerBudgetAdaptedFixtureTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Owned receivers expose coupling loss, alignment recovery, attenuation and native persistence.</summary>
    [AvaloniaFact]
    public async Task OwnedReceivers_MisalignAlignAttenuateAndRoundtrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"chiplet-budget-{Guid.NewGuid():N}.lun");
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        try
        {
            await ChipletBudgetFixture.Prepare(session, path);
            var canvas = session.Main.Canvas;
            var receiver = canvas.Dies.RootDies.Single(g => g.GroupName == "Receiver Chiplet");
            var process = JsonSerializer.Serialize(receiver.ProcessBinding);
            var originalConnections = canvas.ConnectionManager.Connections.ToArray();
            var link = originalConnections.Single(c => c.IsCrossChipletFacetLink);
            link.StartPin.GetAbsolutePosition().ShouldBe((310d, 9.5d));
            link.EndPin.GetAbsolutePosition().ShouldBe((310d, 9.5d));

            await ChipletBudgetFixture.Call(session, "place_component", new { type = "Photodetector", pdk = "Demo PDK",
                name = "budget_receiver", attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = 5 });
            var detector = receiver.ChildComponents.Single(c => c.HumanReadableName == "budget_receiver");
            detector.ParentGroup.ShouldBeSameAs(receiver);
            detector.PhysicalX.ShouldBe(520);
            var attachment = canvas.ConnectionManager.Connections.Except(originalConnections).ShouldHaveSingleItem();
            new[] { attachment.StartPin, attachment.EndPin }.ShouldContain(detector.PhysicalPins.Single(p => p.Name == "in"));

            // A disconnected local launcher gives a same-die control without altering the shipped optical chain.
            await ChipletBudgetFixture.Call(session, "place_component", new { type = "Grating Coupler", pdk = "Demo PDK",
                name = "control_source", attach_to = "Receiver Chiplet.b_wg_b0", pin = "fiber", gap_um = 100, connect = false });
            await ChipletBudgetFixture.Call(session, "place_component", new { type = "Photodetector", pdk = "Demo PDK",
                name = "control_receiver", attach_to = "control_source.waveguide", pin = "in", gap_um = 5 });
            var control = receiver.ChildComponents.Single(c => c.HumanReadableName == "control_receiver");
            control.ParentGroup.ShouldBeSameAs(receiver);
            JsonSerializer.Serialize(receiver.ProcessBinding).ShouldBe(process);
            await ChipletBudgetFixture.SetSourcePower(session, path, 1);
            var baseline = await ChipletBudgetFixture.Budget(session);
            ChipletBudgetAssertions.Check(baseline, 0);
            output.WriteLine(JsonSerializer.Serialize(baseline));
            baseline.Paths.Count.ShouldBeGreaterThanOrEqualTo(2);
            baseline.Paths.ShouldAllBe(p => p.Status == "pass" && Math.Abs(p.LaunchPowerDbm) < 1e-9);
            baseline.Paths.ShouldContain(p => p.Detector.Contains(detector.Identifier)
                && p.Breakdown.Count(b => b.Kind == "chiplet_link") == 1);
            baseline.Paths.Single(p => p.Detector.Contains(control.Identifier)).Breakdown
                .ShouldNotContain(b => b.Kind == "chiplet_link");

            await ChipletBudgetFixture.Call(session, "move_die", new { die = "Receiver Chiplet", dx = 0, dy = 1 });
            var shifted = await ChipletBudgetFixture.Budget(session);
            // Equal 1.5 um Gaussian waists at zero gap: -10 log10(exp(-d^2 / w^2)).
            const double WaistMicrometers = 1.5;
            var extraLoss = 10 / Math.Log(10) / (WaistMicrometers * WaistMicrometers);
            ChipletBudgetAssertions.Check(shifted, extraLoss);
            ChipletBudgetAssertions.CompareMargins(baseline, shifted, extraLoss, 0);

            var currentLink = canvas.ConnectionManager.Connections.Single(c => c.IsCrossChipletFacetLink);
            currentLink.StartPin.ParentComponent.ModeFieldDiameterMicrometers.ShouldBe(3);
            currentLink.EndPin.ParentComponent.ModeFieldDiameterMicrometers.ShouldBe(3);
            new ChipletAlignmentService(canvas, session.Services.GetRequiredService<CommandManager>())
                .TryAlign(currentLink, baseline.Paths[0].WavelengthNm).ShouldBeNull();
            var aligned = await ChipletBudgetFixture.Budget(session);
            ChipletBudgetAssertions.Check(aligned, 0);
            ChipletBudgetAssertions.CompareMargins(baseline, aligned, 0, 0);

            await ChipletBudgetFixture.SetSourcePower(session, path, 0.1);
            var attenuated = await ChipletBudgetFixture.Budget(session);
            ChipletBudgetAssertions.Check(attenuated, 0);
            ChipletBudgetAssertions.CompareMargins(aligned, attenuated, 10, 10, sourceDrop: 10);
            attenuated.Paths.ShouldAllBe(p => Math.Abs(p.LaunchPowerDbm + 10) < 1e-9);
            attenuated.WeakestPath!.Status.ShouldBe("fail");
            attenuated.Paths.Single(p => p.Detector.Contains(control.Identifier)).Status.ShouldBe("pass");
            attenuated.WeakestPath!.Detector.ShouldContain(detector.Identifier);
            attenuated.WeakestPath.MarginDb.ShouldBe(attenuated.Paths.Min(p => p.MarginDb), 1e-9);

            var identities = ChipletBudgetFixture.Identities(session);
            var endpoints = ChipletBudgetFixture.Endpoints(session);
            await ChipletBudgetFixture.Call(session, "save_design", new { path, overwrite = true });
            await ChipletBudgetFixture.Call(session, "open_design", new { path });
            ChipletBudgetFixture.Identities(session).ShouldBe(identities);
            ChipletBudgetFixture.Endpoints(session).ShouldBe(endpoints);
            var reopened = await ChipletBudgetFixture.Budget(session);
            ChipletBudgetAssertions.Roundtrip(attenuated, reopened);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
