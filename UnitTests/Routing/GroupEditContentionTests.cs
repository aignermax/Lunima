using UnitTests.Helpers;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.CrossingInsertion;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_Core.Routing.CrossingInsertion;
using Shouldly;
using UnitTests.Integration;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Routing;

/// <summary>Group editing keeps free straight corridors routable and move undo restores failures.</summary>
public class GroupEditContentionTests
{
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(10000)]
    public async Task StraightGroupWires_SmallNeighbourMove_KeepTheirCorridors(double originX)
    {
        var group = new ComponentGroup("CELL");
        for (int row = 0; row < 12; row++)
        {
            var source = new ComponentGroup($"H{row}") { PhysicalX = originX, PhysicalY = row * 40 };
            var target = new ComponentGroup($"REG{row}") { PhysicalX = originX + 280, PhysicalY = row * 40 };
            group.AddChild(source);
            group.AddChild(target);
            var start = new PhysicalPin { ParentComponent = source, AngleDegrees = 0 };
            var end = new PhysicalPin { ParentComponent = target, AngleDegrees = 180 };
            source.PhysicalPins.Add(start);
            target.PhysicalPins.Add(end);
            var path = new RoutedPath();
            path.Segments.Add(new StraightSegment(originX, row * 40, originX + 280, row * 40, 0));
            group.AddInternalPath(new FrozenWaveguidePath { StartPin = start, EndPin = end, Path = path });
        }
        var canvas = new DesignCanvasViewModel();
        canvas.SetRootChipSize(Math.Max(5000, originX + 1000), 5000);
        canvas.AddComponent(group);
        canvas.EnterGroupEditMode(group);
        await canvas.Dies.PendingGridRebuild;
        canvas.Router.PathfindingGrid!.MaxX.ShouldBeGreaterThan(originX + 280);
        canvas.ConnectionManager.Connections.Count.ShouldBe(12);
        var moved = canvas.Components.First(vm => vm.Component is ComponentGroup { GroupName: "H0" });
        var command = new MoveComponentCommand(canvas, moved, moved.X, moved.Y, moved.X + 20, moved.Y);

        command.Execute();
        await canvas.RecalculateRoutesAsync();

        canvas.ConnectionManager.Connections.ShouldAllBe(c => !c.IsBlockedFallback);
        command.Undo();
        await canvas.Dies.PendingGridRebuild;
        await canvas.RecalculateRoutesAsync();
        canvas.ConnectionManager.Connections.ShouldAllBe(c => !c.IsBlockedFallback);
    }

    /// <summary>
    /// ARRAY0 of the nested arrays fixture sits at x = 6000 µm, beyond the fixed 5 mm grid group
    /// editing once routed on: moving its first source sub-group 20 µm right must keep every
    /// other wire, crossing and freeze state, re-route only the moved wire (a straight
    /// corridor, now 20 µm shorter), and undo must restore everything.
    /// </summary>
    [AvaloniaFact]
    [Trait("Category", "Slow")]
    public async Task NestedArray_SmallGroupMove_PreservesGeometryAndCrossings_AndUndoRestoresEverything()
    {
        const double MoveMicrometers = 20;
        var (canvas, fileOps, _) = await MziFringeAnalysis.LoadDesignFromPath(
            await RoutingFixtures.PathAsync(RoutingFixture.NestedArrays));
        await fileOps.PostLoadRouting;
        var templates = TestPdkLoader.LoadAllTemplates();
        var preferred = CrossingComponentInstance.PreferredPdksOf(canvas.Components.Select(c => c.Component), templates);
        var binder = new CrossingInsertionCanvasBinder(canvas,
            () => CrossingComponentInstance.CreateFromTemplates(templates, preferred), action => action());
        var commands = new CommandManager();
        binder.UndoJournal.Attach(commands);
        canvas.CommandManager = commands;
        var cell = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
            .Single(g => g.GroupName == "ARRAY0");
        cell.PhysicalX.ShouldBeGreaterThan(5100, "the array must lie beyond the old fixed group grid (fixture sanity)");
        canvas.EnterGroupEditMode(cell);
        await canvas.Dies.PendingGridRebuild;
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(TimeSpan.FromSeconds(60));
        var moved = canvas.Components.Single(vm => vm.Component is ComponentGroup { GroupName: "SRC0" });
        var before = BlockedIds(canvas);
        before.Count.ShouldBe(1, "the walled-in wire is the array's one blocked path (fixture sanity)");
        var sourceScopes = cell.ChildComponents.OfType<ComponentGroup>()
            .Where(g => g.GroupName.StartsWith("SRC", StringComparison.Ordinal)).Select(g => new ComponentWireScope(g)).ToArray();
        var destinationScopes = cell.ChildComponents.OfType<ComponentGroup>()
            .Where(g => g.GroupName.StartsWith("DST", StringComparison.Ordinal)).Select(g => new ComponentWireScope(g)).ToArray();
        // The walled-in wire also runs from a source to a destination; it is blocked from the start.
        var straightIds = canvas.ConnectionManager.Connections
            .Where(c => !c.IsBlockedFallback)
            .Where(c => sourceScopes.Any(s => s.Touches(c)) && destinationScopes.Any(s => s.Touches(c)))
            .Select(c => c.Id).ToHashSet();
        straightIds.ShouldNotBeEmpty();
        var scope = new ComponentWireScope(moved.Component);
        int affected = canvas.ConnectionManager.Connections.Count(scope.Touches);
        affected.ShouldBeGreaterThan(0);
        var affectedIds = canvas.ConnectionManager.Connections.Where(scope.Touches).Select(c => c.Id).ToHashSet();
        var geometry = GroupEditGeometrySnapshot.Capture(canvas);
        geometry.Crossings.Count.ShouldBe(NestedArrayLayout.CrossingsPerArray);
        geometry.Wires.Count.ShouldBe(NestedArrayLayout.WiresPerArray);
        var originalPosition = (moved.X, moved.Y);
        var evidence = new GroupEditJourneyEvidence(canvas);
        evidence.Capture("before");

        commands.ExecuteCommand(new MoveComponentCommand(canvas, moved, moved.X, moved.Y, moved.X + MoveMicrometers, moved.Y));
        geometry.AssertPreserved(canvas, affectedIds);
        await canvas.Dies.PendingGridRebuild;
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        moved.X.ShouldBe(originalPosition.X + MoveMicrometers);
        canvas.ConnectionManager.Connections.Where(c => affectedIds.Contains(c.Id))
            .ShouldAllBe(c => c.FrozenPathStillMatchesPins());
        evidence.Capture("move");
        geometry.AssertPreserved(canvas, affectedIds);
        var corridorId = straightIds.Intersect(affectedIds).Single();
        var corridor = canvas.ConnectionManager.Connections.Single(c => c.Id == corridorId);
        var segment = corridor.RoutedPath!.Segments.ShouldHaveSingleItem().ShouldBeOfType<StraightSegment>();
        segment.StartPoint.Y.ShouldBe(segment.EndPoint.Y);
        segment.LengthMicrometers.ShouldBe(NestedArrayLayout.CorridorLength - MoveMicrometers, 1e-9);
        evidence.CaptureCorridor(corridorId);

        BlockedIds(canvas).Count.ShouldBeLessThanOrEqualTo(before.Count + affected);
        BlockedIds(canvas).Intersect(straightIds).ShouldBeEmpty();
        commands.Undo();
        geometry.AssertPreserved(canvas);
        (moved.X, moved.Y).ShouldBe(originalPosition);
        BlockedIds(canvas).Order().ShouldBe(before.Order());
        await canvas.Dies.PendingGridRebuild;
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        geometry.AssertPreserved(canvas);
        evidence.Capture("undo");
        BlockedIds(canvas).Order().ShouldBe(before.Order());
    }

    private static HashSet<Guid> BlockedIds(DesignCanvasViewModel canvas) =>
        canvas.ConnectionManager.Connections.Where(c => c.IsBlockedFallback).Select(c => c.Id).ToHashSet();
}
