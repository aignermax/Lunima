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

namespace UnitTests.AgentBridge.Headless;

public class AgentHistoryTests
{
    private static async Task<JsonElement> Ok(HeadlessAgentSession session, string tool, string args = "{}")
    {
        var result = await session.Catalog.InvokeAsync(tool, AgentBridgeTestStack.Parse(args));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return AgentBridgeTestStack.Parse(result.Content[0].Text!);
    }

    [AvaloniaFact]
    public async Task RealCommandsAndDispatch_ReportOrderedEdits_AndReadsDoNotMutate()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var commands = session.Main.CommandManager;
        var a = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        a.Identifier = "a"; a.PhysicalX = 100; a.PhysicalY = 100;
        var b = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        b.Identifier = "b"; b.PhysicalX = 1000; b.PhysicalY = 100;
        var avm = canvas.AddComponent(a);
        canvas.AddComponent(b);

        // The UI's production command and bridge dispatch share the same history.
        commands.ExecuteCommand(new MoveComponentCommand(canvas, avm, 100, 100, 100, 300));
        await Ok(session, "create_connection", """{"from_component":"a","from_pin":"out","to_component":"b","to_pin":"in"}""");
        var wireId = canvas.Connections.Single().Connection.Id.ToString();
        await Ok(session, "delete_component", """{"id":"a"}""");
        var deleted = await Ok(session, "get_history");
        deleted.GetProperty("undo").EnumerateArray().Select(e => e.GetProperty("description").GetString())
            .ShouldBe(new[] { "Delete a", "Connect out to in", "Move a" });
        await Ok(session, "undo");
        var undone = await Ok(session, "get_history");
        undone.GetProperty("redo")[0].GetProperty("description").GetString().ShouldBe("Delete a");
        undone.GetProperty("undo_count").GetInt32().ShouldBe(2);
        undone.GetProperty("redo_count").GetInt32().ShouldBe(1);
        await Ok(session, "redo");
        var history = await Ok(session, "get_history");
        var events = history.GetProperty("events").EnumerateArray().ToArray();
        events.Select(e => e.GetProperty("action").GetString()).ShouldBe(new[] { "execute", "execute", "execute", "undo", "redo" });
        events.Select(e => e.GetProperty("undo_depth").GetInt32()).ShouldBe(new[] { 1, 2, 3, 2, 3 });
        events.Select(e => e.GetProperty("redo_depth").GetInt32()).ShouldBe(new[] { 0, 0, 0, 1, 0 });
        events.Select(e => e.GetProperty("sequence").GetInt64()).ShouldBe(new long[] { 1, 2, 3, 4, 5 });
        events.Select(e => e.GetProperty("entry").GetProperty("kind").GetString())
            .ShouldBe(new[] { "move", "connect", "delete_component", "delete_component", "delete_component" });
        foreach (var e in events)
        {
            e.GetProperty("timestamp").GetDateTimeOffset().Offset.ShouldBe(TimeSpan.Zero);
            var entry = e.GetProperty("entry");
            entry.GetProperty("metadata_status").GetString().ShouldBe("available");
            entry.GetProperty("component_ids").EnumerateArray().Select(x => x.GetString()).ShouldContain(a.Id.ToString());
            entry.GetProperty("edit_scope").GetArrayLength().ShouldBe(0);
        }
        foreach (var e in events.Skip(1))
            e.GetProperty("entry").GetProperty("connection_ids").EnumerateArray().Select(x => x.GetString()).ShouldContain(wireId);
        events[1].GetProperty("entry").GetProperty("component_ids").EnumerateArray().Select(x => x.GetString())
            .ShouldBe(new[] { a.Id.ToString(), b.Id.ToString() });
        (await Ok(session, "get_history")).GetRawText().ShouldBe(history.GetRawText());
        var bounded = await Ok(session, "get_history", """{"limit":1}""");
        bounded.GetProperty("events").GetArrayLength().ShouldBe(1);
        bounded.GetProperty("events_omitted").GetInt32().ShouldBe(4);
        bounded.GetProperty("undo_omitted").GetInt32().ShouldBe(2);
        var refused = await session.Catalog.InvokeAsync("move_component", AgentBridgeTestStack.Parse("""{"id":"missing","dx":1}"""));
        refused.IsError.ShouldBeTrue();
        (await Ok(session, "get_history")).GetRawText().ShouldBe(history.GetRawText());

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".lun");
        try
        {
            await Ok(session, "place_component", """{"type":"1x2 MMI Splitter","x":1500,"y":1500,"name":"persisted"}""");
            await Ok(session, "save_design", JsonSerializer.Serialize(new { path }));
            await Ok(session, "open_design", JsonSerializer.Serialize(new { path }));
            var opened = await Ok(session, "get_history");
            AssertEmptyGeneration(opened, history);
            canvas.Components.ShouldNotBeEmpty();
            var loaded = canvas.Components.First();
            commands.ExecuteCommand(new MoveComponentCommand(canvas, loaded, loaded.X, loaded.Y, loaded.X + 100, loaded.Y));
            await Ok(session, "new_design");
            AssertEmptyGeneration(await Ok(session, "get_history"), opened);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task NestedNavigation_IsObservedWithoutAddingUndoEntries()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var outer = new ComponentGroup { GroupName = "outer" };
        var inner = new ComponentGroup { GroupName = "inner" };
        outer.AddChild(inner);
        session.Main.Canvas.AddComponent(outer);
        session.Main.Canvas.EnterGroupEditMode(outer);
        session.Main.Canvas.EnterGroupEditMode(inner);
        session.Main.Canvas.NavigateToBreadcrumbLevel(outer);
        session.Main.Canvas.ExitToRoot();
        var history = await Ok(session, "get_history");
        history.GetProperty("undo_count").GetInt32().ShouldBe(0);
        var events = history.GetProperty("events").EnumerateArray().ToArray();
        events.Select(e => e.GetProperty("action").GetString())
            .ShouldBe(new[] { "enter_group", "enter_group", "leave_group", "leave_group" });
        events.Select(e => e.GetProperty("entry").GetProperty("component_ids")[0].GetString())
            .ShouldBe(new[] { outer.Id.ToString(), inner.Id.ToString(), inner.Id.ToString(), outer.Id.ToString() });
        events.Select(e => e.GetProperty("scope_after").GetArrayLength()).ShouldBe(new[] { 1, 2, 1, 0 });
        events[2].GetProperty("entry").GetProperty("edit_scope").EnumerateArray().Select(x => x.GetString())
            .ShouldBe(new[] { outer.Id.ToString(), inner.Id.ToString() });
        session.Main.CommandManager.ExecuteCommand(new EnterGroupEditModeCommand(session.Main.Canvas, outer));
        session.Main.CommandManager.Undo().ShouldBeTrue();
        session.Main.CommandManager.Redo().ShouldBeTrue();
        var replay = (await Ok(session, "get_history")).GetProperty("events").EnumerateArray().Skip(4).ToArray();
        replay.Select(e => e.GetProperty("action").GetString())
            .ShouldBe(new[] { "enter_group", "execute", "leave_group", "undo", "enter_group", "redo" });
        replay.Last().GetProperty("undo_depth").GetInt32().ShouldBe(1);
    }

    [AvaloniaFact]
    public async Task EditInsideNestedGroup_RetainsItsScopeAfterLeaving()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var outer = new ComponentGroup("outer");
        var inner = new ComponentGroup("inner");
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        part.Identifier = "inside";
        inner.AddChild(part);
        outer.AddChild(inner);
        var canvas = session.Main.Canvas;
        canvas.AddComponent(outer);
        canvas.EnterGroupEditMode(outer);
        canvas.EnterGroupEditMode(inner);
        var vm = canvas.Components.Single();
        session.Main.CommandManager.ExecuteCommand(new MoveComponentCommand(canvas, vm, vm.X, vm.Y, vm.X + 100, vm.Y));
        canvas.ExitToRoot();
        var history = await Ok(session, "get_history");
        history.GetProperty("undo")[0].GetProperty("edit_scope").EnumerateArray().Select(x => x.GetString())
            .ShouldBe(new[] { outer.Id.ToString(), inner.Id.ToString() });
        history.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("action").GetString())
            .ShouldBe(new[] { "enter_group", "enter_group", "execute", "leave_group", "leave_group" });
    }

    private static void AssertEmptyGeneration(JsonElement current, JsonElement previous)
    {
        current.GetProperty("history_generation").GetString().ShouldNotBe(previous.GetProperty("history_generation").GetString());
        current.GetProperty("undo_count").GetInt32().ShouldBe(0);
        current.GetProperty("redo_count").GetInt32().ShouldBe(0);
        current.GetProperty("events").GetArrayLength().ShouldBe(0);
    }
}
