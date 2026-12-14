using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.CrossingInsertion;
using Shouldly;
using UnitTests.Routing.CrossingInsertion;
using Xunit;

namespace UnitTests.ViewModels;

/// <summary>
/// Undo/redo tests with active crossing insertion (#705): connection and
/// component commands must dissolve crossings instead of leaving orphaned
/// crossing components, and undo must never resurrect sub-connections of a
/// dissolved crossing (ghost pins, duplicate connectivity).
/// </summary>
public class CrossingUndoRedoTests
{
    /// <summary>Bend loss that makes the detour clearly worse than one crossing.</summary>
    private const double ExpensiveBendLossDb = 0.5;

    private sealed record Fixture(
        DesignCanvasViewModel Canvas, CrossingInsertionCanvasBinder Binder,
        CrossingTestCircuit.Terminal ALeft, CrossingTestCircuit.Terminal ARight,
        CrossingTestCircuit.Terminal BTop, CrossingTestCircuit.Terminal BBottom);

    /// <summary>Canvas with crossing insertion enabled and four terminals placed.</summary>
    private static Fixture BuildCanvas(bool connectHorizontalNet)
    {
        var canvas = new DesignCanvasViewModel();
        canvas.InitializeAStarRouting(0, 0, 400, 400);
        canvas.ConnectionManager.DefaultExcessBendLossDbPer90Deg = ExpensiveBendLossDb;

        var binder = new CrossingInsertionCanvasBinder(
            canvas,
            () => new CrossingComponentInstance(
                CrossingTestCircuit.CreateCrossingComponent(), "Crossing 4-Port", "SiEPIC EBeam"),
            uiDispatch: action => action())
        {
            IsEnabled = true,
        };

        var aLeft = CrossingTestCircuit.CreateTerminal("A_left", 0, 95, 0, sourceCoupling: 1.0);
        var aRight = CrossingTestCircuit.CreateTerminal("A_right", 390, 95, 180);
        var bTop = CrossingTestCircuit.CreateTerminal("B_top", 195, 40, 90);
        var bBottom = CrossingTestCircuit.CreateTerminal("B_bottom", 195, 350, 270);
        foreach (var terminal in new[] { aLeft, aRight, bTop, bBottom })
            canvas.AddComponent(terminal.Component);

        canvas.ConnectPins(bTop.PhysicalPin, bBottom.PhysicalPin);
        if (connectHorizontalNet)
            canvas.ConnectPins(aLeft.PhysicalPin, aRight.PhysicalPin);
        canvas.ConnectionManager.RecalculateAllTransmissions();

        return new Fixture(canvas, binder, aLeft, aRight, bTop, bBottom);
    }

    /// <summary>
    /// The canvas connection view-models must mirror the manager, all endpoints
    /// must belong to components present on the canvas (no ghost pins), and no
    /// connection may appear twice (no duplicate connectivity).
    /// </summary>
    private static void AssertCanvasIsConsistent(DesignCanvasViewModel canvas)
    {
        var managed = canvas.ConnectionManager.Connections.ToList();
        managed.Distinct().Count().ShouldBe(managed.Count, "no duplicate connections");
        canvas.Connections.Select(vm => vm.Connection).ShouldBe(managed, ignoreOrder: true);

        var placed = canvas.Components.Select(vm => vm.Component).ToHashSet();
        foreach (var crossing in placed.Where(CAP_Core.Routing.CrossingInsertion.CrossingComponentCatalog.IsCrossing))
        {
            var records = canvas.ConnectionManager.CrossingService!.Records.Count(record => record.CrossingComponent == crossing);
            if (records == 0)
            {
                // Routing chains, including single-crossing chains, are maintained structurally.
                var docked = managed.Where(wire => wire.StartPin.ParentComponent == crossing ||
                    wire.EndPin.ParentComponent == crossing).ToArray();
                crossing.IsInsertedCrossing.ShouldBeTrue("unrecorded crossings must belong to routing chains");
                foreach (var pin in crossing.PhysicalPins)
                    docked.Count(wire => wire.StartPin == pin || wire.EndPin == pin)
                        .ShouldBe(1, "chain crossings must remain fully connected");
            }
            else records.ShouldBe(1, "a crossing must not have duplicate records");
        }
        foreach (var connection in managed)
        {
            placed.ShouldContain(connection.StartPin.ParentComponent, "no ghost start pins");
            placed.ShouldContain(connection.EndPin.ParentComponent, "no ghost end pins");
        }
    }

    /// <summary>Waits until all routing triggered by the commands has settled.</summary>
    private static Task SettleAsync(DesignCanvasViewModel canvas) => canvas.RecalculateRoutesAsync();

    [Fact]
    public void ConsistencyCheck_RejectsCrossingWithoutRecord()
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var orphan = CrossingTestCircuit.CreateCrossingComponent();
        orphan.IsInsertedCrossing = true;
        fixture.Canvas.AddComponent(orphan);
        Should.Throw<ShouldAssertException>(() => AssertCanvasIsConsistent(fixture.Canvas));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, true)]
    public async Task MixedSelection_WithLockedComponent_RestoresBothHistoryBoundaries(bool switchScope, bool deleteWire = false)
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var canvas = fixture.Canvas;
        await SettleAsync(canvas);
        WaveguideConnectionViewModel? extraWire = null;
        if (deleteWire)
        {
            canvas.InitializeAStarRouting(0, 0, 1000, 400);
            var left = CrossingTestCircuit.CreateTerminal("ExtraLeft", 500, 95, 0);
            var right = CrossingTestCircuit.CreateTerminal("ExtraRight", 890, 95, 180);
            canvas.AddComponent(left.Component);
            canvas.AddComponent(right.Component);
            canvas.ConnectPins(left.PhysicalPin, right.PhysicalPin);
            await SettleAsync(canvas);
            extraWire = canvas.Connections.Single(vm => vm.Connection.StartPin == left.PhysicalPin);
        }
        var locked = canvas.Components.Single(vm => vm.Component == fixture.BTop.Component);
        locked.Component.IsLocked = true;
        var terminal = canvas.Components.Single(vm => vm.Component == fixture.ALeft.Component);
        var crossing = canvas.Components.Single(vm =>
            CAP_Core.Routing.CrossingInsertion.CrossingComponentCatalog.IsCrossing(vm.Component));
        var other = new CAP_Core.Components.Core.ComponentGroup();
        canvas.AddComponent(other);
        var before = CaptureExactDesignAssertion(canvas);
        var commands = new CommandManager();
        fixture.Binder.UndoJournal.Attach(commands);
        var steps = new List<IUndoableCommand> { new GroupDeleteCommand(canvas, [crossing, terminal, locked]) };
        if (extraWire != null) steps.Add(new DeleteConnectionCommand(canvas, extraWire));
        commands.ExecuteCommand(new CompositeCommand("Delete selection", steps));
        await SettleAsync(canvas);
        canvas.Components.ShouldNotContain(vm => vm.Component == terminal.Component);
        canvas.Components.Count(vm => vm.Component == locked.Component).ShouldBe(1);
        var after = CaptureExactDesignAssertion(canvas);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            if (switchScope)
                using (canvas.Routing.SuspendAutomaticRouting()) canvas.EnterGroupEditMode(other);
            (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Undo, () => commands.CanUndo)).ShouldBeTrue();
            before();
            (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Redo, () => commands.CanRedo)).ShouldBeTrue();
            after();
        }
    }

    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 3, false)]
    [InlineData(true, 3, true)]
    [InlineData(false, 3, false, true)]
    [InlineData(true, 3, false, true)]
    [InlineData(false, 3, true, true)]
    [InlineData(true, 3, true, true)]
    [InlineData(true, 3, false, true, true)]
    public async Task DeleteCrossings_AfterRoutingReinsertsThem_UndoRestoresExactDesign(
        bool insideGroup, int crossingCount, bool sharedWire, bool multiSelect = false, bool composite = false)
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var canvas = fixture.Canvas;
        canvas.InitializeAStarRouting(0, 0, crossingCount * 500, 400);
        for (var i = 1; i < crossingCount; i++)
        {
            if (sharedWire) AddVerticalNet(canvas, i == 1 ? 95 : 295);
            else AddCrossedNets(canvas, i * 500);
        }
        if (insideGroup || sharedWire)
        {
            using (canvas.Routing.SuspendAutomaticRouting())
            {
                var group = new CreateGroupCommand(canvas, canvas.Components.ToList());
                group.Execute();
                canvas.EnterGroupEditMode(group.CreatedGroup!);
            }
            await SettleAsync(canvas);
            if (!insideGroup)
            {
                var group = canvas.Groups.CurrentEditGroup!;
                canvas.ExitGroupEditMode();
                new UngroupCommand(canvas, group).Execute();
            }
        }
        await SettleAsync(canvas);
        var commands = new CommandManager();
        fixture.Binder.UndoJournal.Attach(commands);
        var components = canvas.Components.Select(vm => vm.Component).ToArray();
        components.Count(CAP_Core.Routing.CrossingInsertion.CrossingComponentCatalog.IsCrossing).ShouldBe(crossingCount);
        var wires = canvas.ConnectionManager.Connections.ToArray();
        var states = new List<Action> { CaptureExactDesignAssertion(canvas) };
        var session = new CAP.Avalonia.Services.AgentBridge.Tools.AgentDesignSession(canvas, commands,
            () => null, new CAP.Avalonia.Services.ExampleDesignsService(new CAP.Avalonia.Services.FileExampleCatalog()));
        var delete = new CAP.Avalonia.Services.AgentBridge.Tools.Edit.DeleteComponentTool(session);
        var undo = new CAP.Avalonia.Services.AgentBridge.Tools.Edit.UndoTool(session);
        var deletionCount = 0;
        var repetitions = multiSelect ? 11 : 33;
        for (var i = 0; i < repetitions; i++)
        {
            var crossings = canvas.Components.Where(vm =>
                CAP_Core.Routing.CrossingInsertion.CrossingComponentCatalog.IsCrossing(vm.Component))
                .OrderBy(vm => vm.X).ToArray();
            if (crossings.Length == 0) break;
            var crossing = crossings[i % crossings.Length];
            if (multiSelect)
            {
                canvas.Selection.ClearSelection();
                foreach (var target in crossings)
                    canvas.Selection.SelectInRectangle(canvas.Components, target.X, target.Y,
                        target.X + target.Width, target.Y + target.Height, addToSelection: true);
                canvas.Selection.SelectedComponents.ShouldBe(crossings, ignoreOrder: true);
                if (composite)
                    commands.ExecuteCommand(new CompositeCommand("Delete selection",
                        [new GroupDeleteCommand(canvas, canvas.Selection.SelectedComponents.ToArray())]));
                else
                    new CAP.Avalonia.ViewModels.Panels.CanvasInteractionViewModel(canvas, commands)
                        .DeleteSelectedCommand.Execute(null);
                await SettleAsync(canvas);
            }
            else
            {
                var result = await delete.ExecuteAsync(System.Text.Json.JsonSerializer.SerializeToElement(new { id = crossing.Component.Identifier }));
                result.IsError.ShouldBeFalse();
            }
            canvas.Components.ShouldNotContain(vm => vm.Component == crossing.Component);
            deletionCount++;
            states.Add(CaptureExactDesignAssertion(canvas));
        }
        deletionCount.ShouldBeGreaterThan(0);
        if (!sharedWire) deletionCount.ShouldBe(repetitions);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            for (var i = deletionCount - 1; i >= 0; i--)
            {
                (await undo.ExecuteAsync(System.Text.Json.JsonSerializer.SerializeToElement(new { }))).IsError.ShouldBeFalse();
                states[i]();
            }
            commands.UndoCount.ShouldBe(0);
            commands.RedoCount.ShouldBe(deletionCount);
            if (cycle == 2) break;
            for (var i = 1; i <= deletionCount; i++)
            {
                (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Redo, () => commands.CanRedo)).ShouldBeTrue();
                states[i]();
                await SettleAsync(canvas);
                states[i]();
            }
            commands.RedoCount.ShouldBe(0);
            commands.UndoCount.ShouldBe(deletionCount);
        }
        if (canvas.Groups.CurrentEditGroup is { } restoredGroup)
        {
            canvas.ExitGroupEditMode();
            restoredGroup.ChildComponents.ShouldBe(components, ignoreOrder: true);
            restoredGroup.InternalPaths.Select(path => (path.StartPin, path.EndPin))
                .ShouldBe(wires.Select(wire => (wire.StartPin, wire.EndPin)), ignoreOrder: true);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public async Task DeleteCrossing_HistoryAfterGroupSwitch_RestoresOwningScope(int depth, bool switchBeforeUndo)
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var canvas = fixture.Canvas;
        var other = new CAP_Core.Components.Core.ComponentGroup();
        using (canvas.Routing.SuspendAutomaticRouting())
        {
            for (var i = 0; i < depth; i++)
            {
                if (i > 0) canvas.AddComponent(CrossingTestCircuit.CreateTerminal("Sibling", 500, 500, 0).Component);
                var group = new CreateGroupCommand(canvas, canvas.Components.ToList());
                group.Execute();
            }
            canvas.AddComponent(other);
            for (var i = 0; i < depth; i++)
                canvas.EnterGroupEditMode(canvas.Components.Select(vm => vm.Component)
                    .OfType<CAP_Core.Components.Core.ComponentGroup>().Single(group => group != other));
        }
        await SettleAsync(canvas);
        var scope = canvas.Groups.CurrentEditGroup;
        var breadcrumbs = canvas.Groups.BreadcrumbPath.ToArray();
        var commands = new CommandManager();
        fixture.Binder.UndoJournal.Attach(commands);
        var original = CaptureExactDesignAssertion(canvas);
        var crossing = canvas.Components.First(vm =>
            CAP_Core.Routing.CrossingInsertion.CrossingComponentCatalog.IsCrossing(vm.Component));
        commands.ExecuteCommand(new DeleteComponentCommand(canvas, crossing));
        await SettleAsync(canvas);
        var deleted = CaptureExactDesignAssertion(canvas);

        void OpenOtherGroup()
        {
            using (canvas.Routing.SuspendAutomaticRouting())
            {
                canvas.Groups.ExitToRoot();
                canvas.EnterGroupEditMode(other);
            }
        }

        if (switchBeforeUndo) OpenOtherGroup();
        (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Undo, () => commands.CanUndo)).ShouldBeTrue();
        canvas.Groups.CurrentEditGroup.ShouldBeSameAs(scope);
        canvas.Groups.BreadcrumbPath.ShouldBe(breadcrumbs);
        original();
        canvas.Components.ShouldContain(vm => vm.Component == crossing.Component);
        commands.RedoCount.ShouldBe(1);

        OpenOtherGroup();
        (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Redo, () => commands.CanRedo)).ShouldBeTrue();
        canvas.Groups.CurrentEditGroup.ShouldBeSameAs(scope);
        canvas.Groups.BreadcrumbPath.ShouldBe(breadcrumbs);
        canvas.Components.ShouldNotContain(vm => vm.Component == crossing.Component);
        if (!switchBeforeUndo) deleted();
        AssertCanvasIsConsistent(canvas);
        commands.RedoCount.ShouldBe(0);
        commands.UndoCount.ShouldBe(1);
        other.ChildComponents.ShouldBeEmpty();
        other.InternalPaths.ShouldBeEmpty();

        (await canvas.Routing.ExecuteHistoryChangeAsync(commands.Undo, () => commands.CanUndo)).ShouldBeTrue();
        canvas.Components.ShouldContain(vm => vm.Component == crossing.Component);
        original();
        AssertCanvasIsConsistent(canvas);
    }

    private static Action CaptureExactDesignAssertion(DesignCanvasViewModel canvas)
    {
        var exactGeometry = UnitTests.Routing.GroupEditGeometrySnapshot.Capture(canvas);
        var components = canvas.Components.Select(vm => vm.Component).ToArray();
        var positions = components.Select(component => (component.PhysicalX, component.PhysicalY)).ToArray();
        var records = canvas.ConnectionManager.CrossingService!.Records.ToArray();
        var wires = canvas.ConnectionManager.Connections.ToArray();
        var endpoints = wires.Select(wire => (wire.StartPin, wire.EndPin)).ToArray();
        var geometry = wires.Select(wire => wire.RoutedPath!.Segments.Select(segment =>
            (segment.StartPoint, segment.EndPoint, segment.LengthMicrometers)).ToArray()).ToArray();
        return () =>
        {
            exactGeometry.AssertPreserved(canvas);
            canvas.Components.Select(vm => vm.Component).ShouldBe(components, ignoreOrder: true);
            canvas.ConnectionManager.Connections.ShouldBe(wires);
            var actualRecords = canvas.ConnectionManager.CrossingService!.Records;
            actualRecords.Select(record => record.CrossingComponent)
                .ShouldBe(records.Select(record => record.CrossingComponent), ignoreOrder: true);
            foreach (var record in records)
            {
                var actual = actualRecords.Single(item => item.CrossingComponent == record.CrossingComponent);
                actual.OriginalA.Id.ShouldBe(record.OriginalA.Id);
                actual.OriginalB.Id.ShouldBe(record.OriginalB.Id);
                actual.SubConnectionsA.ShouldBe(record.SubConnectionsA);
                actual.SubConnectionsB.ShouldBe(record.SubConnectionsB);
                actual.AnchorPositions.ShouldBe(record.AnchorPositions);
            }
            components.Select(component => (component.PhysicalX, component.PhysicalY)).ShouldBe(positions);
            wires.Select(wire => (wire.StartPin, wire.EndPin)).ShouldBe(endpoints);
            for (var i = 0; i < wires.Length; i++)
                wires[i].RoutedPath!.Segments.Select(segment =>
                    (segment.StartPoint, segment.EndPoint, segment.LengthMicrometers)).ShouldBe(geometry[i]);
            AssertCanvasIsConsistent(canvas);
        };
    }

    private static void AddCrossedNets(DesignCanvasViewModel canvas, double offset)
    {
        var left = CrossingTestCircuit.CreateTerminal($"Left{offset}", offset, 95, 0);
        var right = CrossingTestCircuit.CreateTerminal($"Right{offset}", offset + 390, 95, 180);
        var top = CrossingTestCircuit.CreateTerminal($"Top{offset}", offset + 195, 40, 90);
        var bottom = CrossingTestCircuit.CreateTerminal($"Bottom{offset}", offset + 195, 350, 270);
        foreach (var terminal in new[] { left, right, top, bottom }) canvas.AddComponent(terminal.Component);
        canvas.ConnectPins(top.PhysicalPin, bottom.PhysicalPin);
        canvas.ConnectPins(left.PhysicalPin, right.PhysicalPin);
        canvas.ConnectionManager.RecalculateAllTransmissions();
    }

    private static void AddVerticalNet(DesignCanvasViewModel canvas, double x)
    {
        var top = CrossingTestCircuit.CreateTerminal($"Top{x}", x, 40, 90);
        var bottom = CrossingTestCircuit.CreateTerminal($"Bottom{x}", x, 350, 270);
        canvas.AddComponent(top.Component);
        canvas.AddComponent(bottom.Component);
        canvas.ConnectPins(top.PhysicalPin, bottom.PhysicalPin);
        canvas.ConnectionManager.RecalculateAllTransmissions();
    }

    [Fact]
    public async Task DeleteConnectionCommand_OnCrossingSub_DissolvesAndUndoRestoresNet()
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var record = fixture.Binder.Service.Records.ShouldHaveSingleItem();
        var subVm = fixture.Canvas.Connections.First(
            vm => vm.Connection == record.SubConnectionsB[0]);
        var command = new DeleteConnectionCommand(fixture.Canvas, subVm);

        command.Execute();
        await SettleAsync(fixture.Canvas);

        fixture.Canvas.Components.ShouldNotContain(
            vm => vm.Component == record.CrossingComponent,
            "deleting a sub-connection must dissolve the crossing");
        AssertCanvasIsConsistent(fixture.Canvas);

        command.Undo();
        await SettleAsync(fixture.Canvas);

        // Both nets exist again; the routing pass re-evaluates and re-inserts.
        fixture.Binder.Service.Records.Count.ShouldBe(1);
        AssertCanvasIsConsistent(fixture.Canvas);
    }

    [Fact]
    public async Task CreateConnectionCommand_UndoAfterCrossingSplit_RemovesNetCompletely()
    {
        var fixture = BuildCanvas(connectHorizontalNet: false);
        var command = new CreateConnectionCommand(
            fixture.Canvas, fixture.ALeft.PhysicalPin, fixture.ARight.PhysicalPin);

        command.Execute();
        await SettleAsync(fixture.Canvas);
        fixture.Binder.Service.Records.Count.ShouldBe(1, "the new net must trigger an insertion");

        command.Undo();
        await SettleAsync(fixture.Canvas);

        fixture.Binder.Service.Records.ShouldBeEmpty(
            "undoing the connection that caused the crossing must dissolve it");
        var survivor = fixture.Canvas.ConnectionManager.Connections.ShouldHaveSingleItem();
        new[] { survivor.StartPin, survivor.EndPin }.ShouldBe(
            new[] { fixture.BTop.PhysicalPin, fixture.BBottom.PhysicalPin }, ignoreOrder: true,
            customMessage: "the vertical net must be restored unsplit");
        AssertCanvasIsConsistent(fixture.Canvas);

        // Redo re-creates the net; the pass re-inserts a crossing.
        command.Execute();
        await SettleAsync(fixture.Canvas);
        fixture.Binder.Service.Records.Count.ShouldBe(1);
        AssertCanvasIsConsistent(fixture.Canvas);
    }

    [Fact]
    public async Task DeleteComponentCommand_UndoAfterDissolve_RestoresBothNetsWithoutDuplicates()
    {
        var fixture = BuildCanvas(connectHorizontalNet: true);
        var record = fixture.Binder.Service.Records.ShouldHaveSingleItem();
        var terminalVm = fixture.Canvas.Components.First(
            vm => vm.Component == fixture.ARight.Component);
        var command = new DeleteComponentCommand(fixture.Canvas, terminalVm);

        command.Execute();
        await SettleAsync(fixture.Canvas);

        fixture.Canvas.Components.ShouldNotContain(
            vm => vm.Component == record.CrossingComponent,
            "deleting a net endpoint must dissolve the crossing");
        AssertCanvasIsConsistent(fixture.Canvas);

        command.Undo();
        await SettleAsync(fixture.Canvas);

        fixture.Binder.Service.Records.Count.ShouldBe(1,
            "restored nets must be re-evaluated and split again");
        AssertCanvasIsConsistent(fixture.Canvas);
    }
}
