using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Commands.History;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Inspect;
using CAP.Avalonia.ViewModels.Canvas;
using Shouldly;
using Xunit;

namespace UnitTests.AgentBridge;

public class AgentHistoryBoundsTests
{
    private static JsonElement Read(CommandManager commands, int limit = 100) =>
        AgentBridgeTestStack.Parse(AgentToolResult.Json(commands.ReadHistory(limit)).Content[0].Text!);

    [Fact]
    public void RetentionAndPayloadBounds_AreVisible_AndReadsAreStable()
    {
        var commands = new CommandManager();
        for (var i = 0; i < 105; i++) commands.ExecuteCommand(new LegacyCommand(i.ToString()));
        var all = Read(commands);
        all.GetProperty("undo_count").GetInt32().ShouldBe(100);
        all.GetProperty("undo_entries_evicted").GetInt64().ShouldBe(5);
        all.GetProperty("events_evicted").GetInt64().ShouldBe(5);
        all.GetProperty("events")[0].GetProperty("sequence").GetInt64().ShouldBe(6);
        var small = Read(commands, 2);
        small.GetProperty("undo_omitted").GetInt32().ShouldBe(98);
        small.GetProperty("events_omitted").GetInt32().ShouldBe(98);
        small.GetProperty("undo").EnumerateArray().Select(e => e.GetProperty("description").GetString())
            .ShouldBe(new[] { "104", "103" });
        var entry = small.GetProperty("undo")[0];
        entry.GetProperty("metadata_status").GetString().ShouldBe("legacy_unknown");
        entry.GetProperty("component_ids").GetArrayLength().ShouldBe(0);
        entry.GetProperty("edit_scope").ValueKind.ShouldBe(JsonValueKind.Null);
        Read(commands, 2).GetRawText().ShouldBe(small.GetRawText());
        commands.Undo(); commands.Undo(); commands.Undo();
        var redo = Read(commands, 2);
        redo.GetProperty("redo_omitted").GetInt32().ShouldBe(1);
        redo.GetProperty("redo").EnumerateArray().Select(e => e.GetProperty("description").GetString())
            .ShouldBe(new[] { "102", "103" });
        commands.ClearHistory();
        var clear = Read(commands);
        clear.GetProperty("history_generation").GetString().ShouldNotBe(all.GetProperty("history_generation").GetString());
        clear.GetProperty("events_evicted").GetInt64().ShouldBe(0);
        clear.GetProperty("events").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void OversizedMetadata_IsBoundedAtCapture_WithoutInventingLegacyIds()
    {
        var commands = new CommandManager();
        commands.ExecuteCommand(new LargeCommand());
        var entry = Read(commands).GetProperty("undo")[0];
        entry.GetProperty("truncated").GetBoolean().ShouldBeTrue();
        entry.GetProperty("description").GetString()!.Length.ShouldBe(EditingHistory.TextLimit);
        entry.GetProperty("component_ids").GetArrayLength().ShouldBe(EditingHistory.FieldLimit);
        entry.GetProperty("component_ids")[0].GetGuid().ShouldBe(LargeCommand.ComponentId);
        entry.GetProperty("connection_ids").GetArrayLength().ShouldBe(EditingHistory.FieldLimit);
    }

    [Fact]
    public void FailedCommandsAndCanceledReservations_DoNotRecordSuccessfulEvents()
    {
        var commands = new CommandManager();
        Should.Throw<InvalidOperationException>(() => commands.ExecuteCommand(new LegacyCommand("failed", true)));
        var canceled = new LegacyCommand("canceled");
        commands.BeginExecution(canceled);
        commands.CancelExecution(canceled);
        commands.ExecuteCommand(canceled);
        Read(commands).GetProperty("events").GetArrayLength().ShouldBe(0);
        commands.Undo().ShouldBeFalse();
        commands.Redo().ShouldBeFalse();
        Read(commands).GetProperty("events").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void LockedMove_IsExplicitlyNoChange_WhileUndoSemanticsRemainUnchanged()
    {
        var canvas = new DesignCanvasViewModel();
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        component.IsLocked = true;
        var vm = canvas.AddComponent(component);
        var commands = new CommandManager();
        commands.ExecuteCommand(new MoveComponentCommand(canvas, vm, vm.X, vm.Y, vm.X + 100, vm.Y));
        commands.UndoCount.ShouldBe(1);
        Read(commands).GetProperty("events")[0].GetProperty("entry").GetProperty("metadata_status")
            .GetString().ShouldBe("no_change");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("1.5")]
    [InlineData("null")]
    [InlineData("\"5\"")]
    public async Task InvalidLimits_AreToolErrors(string limit)
    {
        var commands = new CommandManager();
        var session = new AgentDesignSession(new DesignCanvasViewModel(), commands, () => null,
            new ExampleDesignsService(new FileExampleCatalog()));
        var tool = new GetHistoryTool(session);
        (await tool.ExecuteAsync(AgentBridgeTestStack.Parse("{\"limit\":" + limit + "}"))).IsError.ShouldBeTrue();
        commands.UndoCount.ShouldBe(0);
    }

    [Fact]
    public void MergedCommands_KeepOneUndoEntry_AndIndividualImmutableEvents()
    {
        var commands = new CommandManager();
        var first = new MergeCommand("first");
        commands.ExecuteCommand(first);
        commands.ExecuteCommand(new MergeCommand("second"));
        commands.UndoCount.ShouldBe(1);
        var history = Read(commands);
        history.GetProperty("events").GetArrayLength().ShouldBe(2);
        history.GetProperty("events")[0].GetProperty("entry").GetProperty("description").GetString().ShouldBe("first");
        history.GetProperty("events")[1].GetProperty("entry").GetProperty("description").GetString().ShouldBe("second");
        history.GetProperty("undo")[0].GetProperty("description").GetString().ShouldBe("second");
        commands.Undo();
        Read(commands).GetProperty("events")[2].GetProperty("undo_depth").GetInt32().ShouldBe(0);
        commands.ExecuteCommand(new LegacyCommand("branch"));
        commands.RedoCount.ShouldBe(0);
        Read(commands).GetProperty("redo").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void FailedUndoAndRedo_DoNotCreateCompletionEvents()
    {
        var commands = new CommandManager();
        var command = new FailingReplayCommand();
        commands.ExecuteCommand(command);
        command.FailUndo = true;
        Should.Throw<InvalidOperationException>(() => commands.Undo());
        Read(commands).GetProperty("events").GetArrayLength().ShouldBe(1);
        commands.ClearHistory();
        command.FailUndo = false;
        commands.ExecuteCommand(command);
        commands.Undo();
        command.FailExecute = true;
        Should.Throw<InvalidOperationException>(() => commands.Redo());
        Read(commands).GetProperty("events").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public void CompositeMetadata_PreservesUnknownStepsAndDeduplicatesKnownIds()
    {
        var commands = new CommandManager();
        commands.ExecuteCommand(new CompositeCommand("mixed", [new LargeCommand(), new LegacyCommand("unknown")]));
        var entry = Read(commands).GetProperty("undo")[0];
        entry.GetProperty("metadata_status").GetString().ShouldBe("partial_unknown");
        entry.GetProperty("component_ids").GetArrayLength().ShouldBe(1);
        entry.GetProperty("component_ids")[0].GetGuid().ShouldBe(LargeCommand.ComponentId);
        commands.ExecuteCommand(new CompositeCommand("unknown", [new LegacyCommand("unknown")]));
        Read(commands).GetProperty("undo")[0].GetProperty("metadata_status").GetString().ShouldBe("partial_unknown");
    }

    private sealed class MergeCommand(string description) : IMergeableCommand
    {
        public string Description { get; private set; } = description;
        public void Execute() { }
        public void Undo() { }
        public bool CanMergeWith(IUndoableCommand other) => other is MergeCommand;
        public void MergeWith(IUndoableCommand other) => Description = other.Description;
    }

    private sealed class FailingReplayCommand : IUndoableCommand
    {
        public bool FailExecute { get; set; }
        public bool FailUndo { get; set; }
        public string Description => "replay";
        public void Execute() { if (FailExecute) throw new InvalidOperationException(); }
        public void Undo() { if (FailUndo) throw new InvalidOperationException(); }
    }

    private class LegacyCommand(string description, bool fails = false) : IUndoableCommand
    {
        public string Description => description;
        public void Execute() { if (fails) throw new InvalidOperationException("failed"); }
        public void Undo() { }
    }

    private sealed class LargeCommand() : LegacyCommand(new string('x', 1000)), IHistoryMetadata
    {
        public static readonly Guid ComponentId = Guid.Parse("ffffffff-aaaa-bbbb-cccc-123456789012");
        public CommandEdit? HistoryEdit => new("move", Enumerable.Repeat(ComponentId, 200),
            Enumerable.Repeat(Guid.Empty, 200));
    }
}
