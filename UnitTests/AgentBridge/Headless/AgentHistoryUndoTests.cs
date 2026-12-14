using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Components.Core;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

public class AgentHistoryUndoTests
{
    [AvaloniaFact]
    public async Task EnterGroup_UndoAfterDirectExit_ReportsNoChange_AndRedoKeepsOriginalEntry()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var group = new ComponentGroup("group");
        canvas.AddComponent(group);
        session.Main.CommandManager.ExecuteCommand(new EnterGroupEditModeCommand(canvas, group));
        var original = (await Ok(session, "get_history")).GetProperty("undo")[0].GetRawText();
        canvas.ExitToRoot();

        await AssertNoChangeUndo(session, original);
        canvas.CurrentEditGroup.ShouldBeNull();
        session.Main.CommandManager.Redo().ShouldBeTrue();
        canvas.CurrentEditGroup.ShouldBe(group);
        session.Main.CommandManager.Undo().ShouldBeTrue();
        var history = await Ok(session, "get_history");
        LastEntry(history).GetProperty("metadata_status").GetString().ShouldBe("available");
        LastEntry(history).GetProperty("component_ids")[0].GetString().ShouldBe(group.Id.ToString());
        session.Main.CommandManager.Redo().ShouldBeTrue();
        canvas.ExitToRoot();
        await AssertNoChangeUndo(session, original);
    }

    [AvaloniaFact]
    public async Task ExitGroup_UndoAfterDirectReentry_ReportsNoChange()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var group = new ComponentGroup("group");
        canvas.AddComponent(group);
        canvas.EnterGroupEditMode(group);
        session.Main.CommandManager.ExecuteCommand(new ExitGroupEditModeCommand(canvas, group));
        var original = (await Ok(session, "get_history")).GetProperty("undo")[0].GetRawText();
        canvas.EnterGroupEditMode(group);
        await AssertNoChangeUndo(session, original);
        canvas.CurrentEditGroup.ShouldBe(group);
    }

    [AvaloniaFact]
    public async Task Move_UndoOutsideItsGroup_ReportsNoChangeAndPreservesEditScope()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var group = new ComponentGroup("group");
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        group.AddChild(part);
        canvas.AddComponent(group);
        canvas.EnterGroupEditMode(group);
        var vm = canvas.Components.Single();
        session.Main.CommandManager.ExecuteCommand(new MoveComponentCommand(canvas, vm, vm.X, vm.Y, vm.X + 100, vm.Y));
        var original = (await Ok(session, "get_history")).GetProperty("undo")[0].GetRawText();
        canvas.ExitToRoot();
        var before = (part.PhysicalX, part.PhysicalY);
        await AssertNoChangeUndo(session, original);
        (part.PhysicalX, part.PhysicalY).ShouldBe(before);
        var history = await Ok(session, "get_history");
        LastEntry(history).GetProperty("edit_scope")[0].GetString().ShouldBe(group.Id.ToString());
    }

    [AvaloniaFact]
    public async Task Move_UndoAlreadyAtStart_ReportsNoChangeAfterEarlierSuccessfulUndo()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var vm = canvas.AddComponent(part);
        var startX = vm.X;
        var startY = vm.Y;
        session.Main.CommandManager.ExecuteCommand(new MoveComponentCommand(canvas, vm, startX, startY, startX + 100, startY));
        await Ok(session, "undo");
        LastEntry(await Ok(session, "get_history")).GetProperty("metadata_status").GetString().ShouldBe("available");
        await Ok(session, "redo");
        var original = (await Ok(session, "get_history")).GetProperty("undo")[0].GetRawText();
        canvas.MoveComponent(vm, startX - vm.X, startY - vm.Y);
        await AssertNoChangeUndo(session, original);
        vm.X.ShouldBe(startX);
        vm.Y.ShouldBe(startY);
    }

    [AvaloniaFact]
    public async Task CompositeGroupMove_UndoWithLockedComponents_ReportsNoChange()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Ok(session, "new_design");
        var canvas = session.Main.Canvas;
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var vm = canvas.AddComponent(part);
        canvas.MoveComponent(vm, 100, 0);
        session.Main.CommandManager.ExecuteCommand(new CompositeCommand("Move selection",
            [new GroupMoveCommand(canvas, [vm], 100, 0)]));
        var original = (await Ok(session, "get_history")).GetProperty("undo")[0].GetRawText();
        part.IsLocked = true;
        var before = (part.PhysicalX, part.PhysicalY);
        await AssertNoChangeUndo(session, original);
        (part.PhysicalX, part.PhysicalY).ShouldBe(before);
    }

    private static async Task AssertNoChangeUndo(HeadlessAgentSession session, string original)
    {
        await Ok(session, "undo");
        var history = await Ok(session, "get_history");
        history.GetProperty("undo_count").GetInt32().ShouldBe(0);
        history.GetProperty("redo_count").GetInt32().ShouldBe(1);
        history.GetProperty("redo")[0].GetRawText().ShouldBe(original);
        var last = history.GetProperty("events").EnumerateArray().Last();
        last.GetProperty("action").GetString().ShouldBe("undo");
        last.GetProperty("undo_depth").GetInt32().ShouldBe(0);
        last.GetProperty("redo_depth").GetInt32().ShouldBe(1);
        var entry = last.GetProperty("entry");
        entry.GetProperty("metadata_status").GetString().ShouldBe("no_change");
        entry.GetProperty("component_ids").GetArrayLength().ShouldBe(0);
        entry.GetProperty("connection_ids").GetArrayLength().ShouldBe(0);
        (await Ok(session, "get_history")).GetRawText().ShouldBe(history.GetRawText());
    }

    private static JsonElement LastEntry(JsonElement history) =>
        history.GetProperty("events").EnumerateArray().Last().GetProperty("entry");

    private static async Task<JsonElement> Ok(HeadlessAgentSession session, string tool)
    {
        var result = await session.Catalog.InvokeAsync(tool, AgentBridgeTestStack.Parse("{}"));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return AgentBridgeTestStack.Parse(result.Content[0].Text!);
    }
}
