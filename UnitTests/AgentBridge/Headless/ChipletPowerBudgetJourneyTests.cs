using System.IO;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Characterizes the blockers to a receiver-budget journey on the shipped chiplet examples.</summary>
public class ChipletPowerBudgetJourneyTests
{
    /// <summary>The downstream receiver cannot fit on the shipped die through port-relative placement.</summary>
    [AvaloniaFact]
    public async Task EdgeCouplerExample_ReceiverPlacementIsBlockedWithoutMutatingDesign()
    {
        const double AttachmentGapMicrometers = 5;
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
        var canvas = session.Main.Canvas;
        var receiver = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
            .Single(c => c.GroupName == "Receiver Chiplet");
        var outline = DieAssembly.OutlineOf(receiver);
        outline.Width.ShouldBe(230);
        outline.Height.ShouldBe(69);
        var componentsBefore = SimulationService.GetAllComponentsRecursively(canvas.Components).ToArray();
        var connectionsBefore = canvas.ConnectionManager.Connections.ToArray();
        connectionsBefore.Where(c => c.IsCrossChipletFacetLink).ShouldHaveSingleItem();

        var result = await session.Catalog.InvokeAsync("place_component", JsonSerializer.SerializeToElement(new
        {
            type = "Photodetector", pdk = "Demo PDK", name = "budget_receiver",
            attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = AttachmentGapMicrometers
        })).WaitAsync(TimeSpan.FromSeconds(60));

        result.IsError.ShouldBeTrue("The exact attachment must not escape the target die.");
        result.Content[0].Text.ShouldBe("The exact attachment position is occupied or off the target die.");
        SimulationService.GetAllComponentsRecursively(canvas.Components).ShouldBe(componentsBefore);
        canvas.ConnectionManager.Connections.ShouldBe(connectionsBefore);
        DieAssembly.OutlineOf(receiver).ShouldBe(outline);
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
