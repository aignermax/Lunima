using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Components.Core;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.AgentBridge.Headless;

public class AgentHistorySelectionTests
{
    private static async Task<JsonElement> Ok(HeadlessAgentSession session, string tool, string args = "{}")
    {
        var result = await session.Catalog.InvokeAsync(tool, AgentBridgeTestStack.Parse(args));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return AgentBridgeTestStack.Parse(result.Content[0].Text!);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectionDelete_RecordsGroupAndMixedDeletesThroughReplay(bool mixed)
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var parts = Enumerable.Range(0, 4).Select(i =>
        {
            var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
            part.Identifier = "p" + i;
            part.PhysicalX = 100 + i * 1000;
            part.PhysicalY = 100;
            return canvas.AddComponent(part);
        }).ToArray();
        await Ok(session, "create_connection", """{"from_component":"p0","from_pin":"out","to_component":"p1","to_pin":"in"}""");
        await Ok(session, "create_connection", """{"from_component":"p2","from_pin":"out","to_component":"p3","to_pin":"in"}""");
        var wires = canvas.Connections.ToArray();
        session.Main.CommandManager.ClearHistory();
        canvas.Selection.SelectedComponents.Add(parts[0]);
        canvas.Selection.SelectedComponents.Add(parts[1]);
        if (mixed) canvas.Selection.SelectedConnections.Add(wires[1]);
        session.Main.DeleteSelectedCommand.Execute(null);
        canvas.Components.Count.ShouldBe(2);
        await Ok(session, "undo");
        canvas.Components.Count.ShouldBe(4);
        await Ok(session, "redo");
        canvas.Components.Count.ShouldBe(2);
        var history = await Ok(session, "get_history");
        var events = history.GetProperty("events").EnumerateArray().ToArray();
        events.Select(e => e.GetProperty("action").GetString()).ShouldBe(new[] { "execute", "undo", "redo" });
        events.Select(e => e.GetProperty("undo_depth").GetInt32()).ShouldBe(new[] { 1, 0, 1 });
        foreach (var e in events)
        {
            var entry = e.GetProperty("entry");
            entry.GetProperty("metadata_status").GetString().ShouldBe("available");
            entry.GetProperty("kind").GetString().ShouldBe(mixed ? "composite" : "delete_component");
            entry.GetProperty("description").GetString().ShouldBe(mixed ? "Delete selection" : "Delete 2 components");
            var ids = entry.GetProperty("component_ids").EnumerateArray().Select(x => x.GetGuid()).ToArray();
            ids.ShouldContain(parts[0].Component.Id);
            ids.ShouldContain(parts[1].Component.Id);
            entry.GetProperty("connection_ids").EnumerateArray().Select(x => x.GetGuid())
                .ShouldBe(wires.Take(mixed ? 2 : 1).Select(w => w.Connection.Id));
        }
    }

    [AvaloniaFact]
    public async Task GroupDrag_RecordsMovedIdsThroughUndoRedo()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var parts = Enumerable.Range(0, 2).Select(_ =>
            canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins())).ToArray();
        foreach (var part in parts) canvas.Selection.SelectedComponents.Add(part);
        session.Main.StartGroupMove(canvas.Selection.SelectedComponents);
        foreach (var part in parts) canvas.MoveComponent(part, 100, 200);
        session.Main.EndGroupMove(canvas.Selection.SelectedComponents);
        await Ok(session, "undo");
        await Ok(session, "redo");
        var history = await Ok(session, "get_history");
        history.GetProperty("undo_count").GetInt32().ShouldBe(1);
        var events = history.GetProperty("events").EnumerateArray().ToArray();
        events.Length.ShouldBe(3);
        foreach (var e in events)
        {
            var entry = e.GetProperty("entry");
            entry.GetProperty("metadata_status").GetString().ShouldBe("available");
            entry.GetProperty("kind").GetString().ShouldBe("move");
            entry.GetProperty("component_ids").EnumerateArray().Select(x => x.GetGuid())
                .ShouldBe(parts.Select(p => p.Component.Id));
        }
    }

    [AvaloniaFact]
    public async Task MergedMoves_PreserveTruncatedScopeInUndoAndRedoEntry()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var groups = Enumerable.Range(0, 101).Select(i => new ComponentGroup("g" + i)).ToArray();
        for (var i = 1; i < groups.Length; i++) groups[i - 1].AddChild(groups[i]);
        groups.Last().AddChild(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        canvas.AddComponent(groups[0]);
        foreach (var group in groups) canvas.EnterGroupEditMode(group);
        var vm = canvas.Components.Single();
        var commands = session.Main.CommandManager;
        commands.ExecuteCommand(new MoveComponentCommand(canvas, vm, vm.X, vm.Y, vm.X + 100, vm.Y));
        commands.ExecuteCommand(new MoveComponentCommand(canvas, vm, vm.X, vm.Y, vm.X + 100, vm.Y));
        commands.UndoCount.ShouldBe(1);
        AssertScope((await Ok(session, "get_history")).GetProperty("undo")[0]);
        await Ok(session, "undo");
        var undone = await Ok(session, "get_history");
        AssertScope(undone.GetProperty("redo")[0]);
        AssertScope(undone.GetProperty("events").EnumerateArray().Last().GetProperty("entry"));
        await Ok(session, "redo");
        AssertScope((await Ok(session, "get_history")).GetProperty("undo")[0]);

        void AssertScope(JsonElement entry)
        {
            entry.GetProperty("truncated").GetBoolean().ShouldBeTrue();
            entry.GetProperty("edit_scope").EnumerateArray().Select(x => x.GetGuid())
                .ShouldBe(groups.Take(100).Select(g => g.Id));
        }
    }
}
