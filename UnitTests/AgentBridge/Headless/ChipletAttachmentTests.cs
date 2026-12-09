using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP.Avalonia.Commands;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Verifies receiver attachment on a temporary native chiplet design.</summary>
public class ChipletAttachmentTests
{
    /// <summary>An attached receiver retains its die, wire and reachability through undo and native reload.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnlargedNativeReceiver_AttachmentPersistsAndUndoes(bool connect)
    {
        var path = Path.Combine(Path.GetTempPath(), $"chiplet-budget-{Guid.NewGuid():N}.lun");
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        try
        {
            await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
            var identities = Identities(session);
            await Call(session, "save_design", new { path, overwrite = true });
            var original = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            var adapted = original.DeepClone();
            var receiverData = adapted["Groups"]!.AsArray()
                .Single(g => g!["GroupDto"]!["GroupName"]!.GetValue<string>() == "Receiver Chiplet")!;
            receiverData["Die"]!["WidthMicrometers"].GetValue<double>().ShouldBe(230);
            receiverData["Die"]!["HeightMicrometers"].GetValue<double>().ShouldBe(69);
            receiverData["Die"]!["WidthMicrometers"] = 500;
            receiverData["Die"]!["HeightMicrometers"] = 300;
            await File.WriteAllTextAsync(path, adapted.ToJsonString());
            await Call(session, "open_design", new { path });
            Identities(session).ShouldBe(identities);

            var canvas = session.Main.Canvas;
            var receiver = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
                .Single(g => g.GroupName == "Receiver Chiplet");
            var outline = DieAssembly.OutlineOf(receiver);
            outline.Width.ShouldBe(500);
            outline.Height.ShouldBe(300);
            var connections = canvas.ConnectionManager.Connections.ToArray();
            connections.Length.ShouldBe(4);
            var link = connections.Single(c => c.IsCrossChipletFacetLink);
            var start = link.StartPin.GetAbsolutePosition();
            var end = link.EndPin.GetAbsolutePosition();
            start.ShouldBe((310d, 9.5d));
            end.ShouldBe(start);

            canvas.Surface.LastWorkedDie = canvas.Dies.RootDies.Single(d => d != receiver);
            var processBefore = JsonSerializer.Serialize(receiver.ProcessBinding);
            await Call(session, "place_component", new { type = "Photodetector", pdk = "Demo PDK", name = "budget_receiver",
                attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = 5, connect });
            var detector = receiver.ChildComponents.Single(c => c.HumanReadableName == "budget_receiver");
            detector.PhysicalX.ShouldBe(520);
            detector.PhysicalY.ShouldBeGreaterThanOrEqualTo(-25);
            (detector.PhysicalX + detector.WidthMicrometers).ShouldBeLessThanOrEqualTo(810);
            (detector.PhysicalY + detector.HeightMicrometers).ShouldBeLessThanOrEqualTo(275);
            detector.ParentGroup.ShouldBeSameAs(receiver);
            session.Services.GetRequiredService<AgentDesignSession>().Placement.ResolveComponentPdkSource(detector).ShouldBe("Demo PDK");
            var pin = detector.PhysicalPins.Single(p => p.Name == "in");
            var target = receiver.ExternalPins.Single(p => p.Name == "b_wg_b0").InternalPin;
            (pin.GetAbsolutePosition().x - target.GetAbsolutePosition().x).ShouldBe(5);
            pin.GetAbsolutePosition().y.ShouldBe(target.GetAbsolutePosition().y);
            JsonSerializer.Serialize(receiver.ProcessBinding).ShouldBe(processBefore);
            if (!connect)
            {
                canvas.ConnectionManager.Connections.Count.ShouldBe(4);
                var transmitter = canvas.Dies.RootDies.Single(d => d != receiver);
                var crossDie = await session.Catalog.InvokeAsync("create_connection", JsonSerializer.SerializeToElement(new
                {
                    from_component = transmitter.GroupName,
                    from_pin = transmitter.ExternalPins.First(p => p.InternalPin.IsPlanarRoutable).Name,
                    to_component = "budget_receiver", to_pin = "in",
                }));
                crossDie.IsError.ShouldBeTrue();
                crossDie.Content[0].Text.ShouldContain("cannot cross a die edge");
                canvas.ConnectionManager.Connections.ShouldBe(connections);
                var connection = await Call(session, "create_connection", new { from_component = "Receiver Chiplet", from_pin = "b_wg_b0",
                    to_component = "budget_receiver", to_pin = "in" });
                connection.GetProperty("connection").ValueKind.ShouldBe(JsonValueKind.Object);
            }
            canvas.ConnectionManager.Connections.Count.ShouldBe(5);
            var attachment = canvas.ConnectionManager.Connections.Except(connections).ShouldHaveSingleItem();
            new[] { attachment.StartPin, attachment.EndPin }.ShouldContain(pin);
            new[] { attachment.StartPin, attachment.EndPin }.ShouldContain(target);
            link.StartPin.GetAbsolutePosition().ShouldBe(start);
            link.EndPin.GetAbsolutePosition().ShouldBe(end);
            var report = await Call(session, "power_budget", new { });
            report.GetProperty("paths").GetArrayLength().ShouldBeGreaterThan(0);
            report.GetProperty("paths").EnumerateArray().ShouldAllBe(p =>
                p.GetProperty("detector").GetString()!.Contains(detector.Identifier));
            report.GetProperty("paths").EnumerateArray().ShouldContain(p =>
                p.GetProperty("breakdown").EnumerateArray().Any(b => b.GetProperty("kind").GetString() == "chiplet_link"));
            await Call(session, "undo", new { });
            if (!connect) await Call(session, "undo", new { });
            receiver.ChildComponents.ShouldNotContain(detector);
            canvas.ConnectionManager.Connections.Count.ShouldBe(4);
            canvas.ConnectionManager.Connections.ShouldAllBe(c => c.StartPin.ParentComponent != detector
                && c.EndPin.ParentComponent != detector);
            await Call(session, "redo", new { });
            if (!connect) await Call(session, "redo", new { });
            receiver.ChildComponents.ShouldContain(detector);
            canvas.ConnectionManager.Connections.Count.ShouldBe(5);
            await Call(session, "save_design", new { path, overwrite = true });
            await Call(session, "open_design", new { path });
            var reopened = session.Main.Canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
                .Single(g => g.GroupName == "Receiver Chiplet");
            var reopenedDetector = reopened.ChildComponents.Single(c => c.HumanReadableName == "budget_receiver");
            reopenedDetector.ParentGroup.ShouldBeSameAs(reopened);
            session.Services.GetRequiredService<AgentDesignSession>().Placement.ResolveComponentPdkSource(reopenedDetector).ShouldBe("Demo PDK");
            JsonSerializer.Serialize(reopened.ProcessBinding).ShouldBe(processBefore);
            session.Main.Canvas.ConnectionManager.Connections.Count.ShouldBe(5);
            (await Call(session, "power_budget", new { })).GetProperty("paths").GetArrayLength().ShouldBeGreaterThan(0);

            receiverData["Die"]!["WidthMicrometers"] = 230;
            receiverData["Die"]!["HeightMicrometers"] = 69;
            JsonNode.DeepEquals(original, adapted).ShouldBeTrue();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static string[] Identities(HeadlessAgentSession session) =>
        SimulationService.GetAllComponentsRecursively(session.Main.Canvas.Components)
            .Select(c => c.Identifier).Order().ToArray();

    /// <summary>Rejected attachments must not leave a part, rename, wire or undo entry behind.</summary>
    [AvaloniaTheory]
    [InlineData("off-die", "off the target die")]
    [InlineData("process", "process")]
    [InlineData("vertical", "rolled back")]
    public async Task RejectedAttachment_IsAtomic(string failure, string message)
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "load_example", new { name = "Two Chiplets - Edge-Coupler Link.lun" });
        var canvas = session.Main.Canvas;
        var receiver = canvas.Dies.RootDies.Single(d => d.GroupName == "Receiver Chiplet");
        if (failure != "off-die")
            receiver.Die = receiver.Die! with { WidthMicrometers = 500, HeightMicrometers = 300 };
        if (failure == "process")
            receiver.ProcessBinding = new CAP_Core.Components.Process.ActiveProcessSelection(
                "Other fabrication process", null, new[] { "other-pdk" }, false);
        if (failure == "vertical")
            receiver.ExternalPins.Single(p => p.Name == "b_wg_b0").InternalPin.PortType = "vertical_te";
        var identities = Identities(session);
        var wires = canvas.ConnectionManager.Connections.ToArray();
        var commands = session.Services.GetRequiredService<CommandManager>();
        var undoCount = commands.UndoCount;
        var redoCount = commands.RedoCount;
        var result = await session.Catalog.InvokeAsync("place_component", JsonSerializer.SerializeToElement(new
        {
            type = "Photodetector", pdk = "Demo PDK", name = "must_not_survive",
            attach_to = "Receiver Chiplet.b_wg_b0", pin = "in", gap_um = 5, nudge = true,
        })).WaitAsync(TimeSpan.FromSeconds(60));
        result.IsError.ShouldBeTrue();
        result.Content[0].Text.ShouldContain(message);
        Identities(session).ShouldBe(identities);
        canvas.ConnectionManager.Connections.ShouldBe(wires);
        commands.UndoCount.ShouldBe(undoCount);
        commands.RedoCount.ShouldBe(redoCount);
        receiver.ChildComponents.ShouldAllBe(c => c.HumanReadableName != "must_not_survive");
        (await Call(session, "power_budget", new { })).GetProperty("paths").GetArrayLength().ShouldBe(0);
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
