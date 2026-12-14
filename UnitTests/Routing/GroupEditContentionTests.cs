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

namespace UnitTests.Routing;

/// <summary>
/// A small move inside a group of the shipped RAM example keeps every untouched wire and
/// crossing exactly as it was, re-routes the moved component's straight corridor, and undo
/// restores the original state, including which wires are blocked.
/// </summary>
public class GroupEditContentionTests
{
    [AvaloniaFact]
    [Trait("Category", "Slow")]
    public async Task RamCell_SmallGroupMove_PreservesGeometryAndCrossings_AndUndoRestoresEverything()
    {
        var (canvas, fileOps, _) = await MziFringeAnalysis.LoadExample("Logic Gate RAM 2x4.lun");
        await fileOps.PostLoadRouting;
        var templates = TestPdkLoader.LoadAllTemplates();
        var preferred = CrossingComponentInstance.PreferredPdksOf(canvas.Components.Select(c => c.Component), templates);
        var binder = new CrossingInsertionCanvasBinder(canvas,
            () => CrossingComponentInstance.CreateFromTemplates(templates, preferred), action => action());
        var commands = new CommandManager();
        binder.UndoJournal.Attach(commands);
        canvas.CommandManager = commands;
        var cell = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>()
            .Single(g => g.GroupName == "CELL0");
        canvas.EnterGroupEditMode(cell);
        await canvas.Dies.PendingGridRebuild;
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(TimeSpan.FromSeconds(60));
        var moved = canvas.Components.First(vm => vm.Component is ComponentGroup g && g.GroupName.StartsWith("H0", StringComparison.Ordinal));
        var before = BlockedIds(canvas);
        var holdScopes = cell.ChildComponents.OfType<ComponentGroup>()
            .Where(g => g.GroupName.StartsWith("H0", StringComparison.Ordinal)).Select(g => new ComponentWireScope(g)).ToArray();
        var registerScopes = cell.ChildComponents.OfType<ComponentGroup>()
            .Where(g => g.GroupName.StartsWith("REG0", StringComparison.Ordinal)).Select(g => new ComponentWireScope(g)).ToArray();
        var straightIds = canvas.ConnectionManager.Connections
            .Where(c => holdScopes.Any(s => s.Touches(c)) && registerScopes.Any(s => s.Touches(c)))
            .Select(c => c.Id).ToHashSet();
        straightIds.ShouldNotBeEmpty();
        var scope = new ComponentWireScope(moved.Component);
        int affected = canvas.ConnectionManager.Connections.Count(scope.Touches);
        affected.ShouldBeGreaterThan(0);
        var affectedIds = canvas.ConnectionManager.Connections.Where(scope.Touches).Select(c => c.Id).ToHashSet();
        var geometry = GroupEditGeometrySnapshot.Capture(canvas);
        geometry.Crossings.Count.ShouldBe(33);
        geometry.Wires.Count.ShouldBe(110);
        var originalPosition = (moved.X, moved.Y);
        var evidence = new GroupEditJourneyEvidence(canvas);
        evidence.Capture("before");

        commands.ExecuteCommand(new MoveComponentCommand(canvas, moved, moved.X, moved.Y, moved.X + 20, moved.Y));
        geometry.AssertPreserved(canvas, affectedIds);
        await canvas.Dies.PendingGridRebuild;
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        moved.X.ShouldBe(originalPosition.X + 20);
        canvas.ConnectionManager.Connections.Where(c => affectedIds.Contains(c.Id))
            .ShouldAllBe(c => c.FrozenPathStillMatchesPins());
        evidence.Capture("move");
        geometry.AssertPreserved(canvas, affectedIds);
        var corridorId = straightIds.Intersect(affectedIds).Single();
        var corridor = canvas.ConnectionManager.Connections.Single(c => c.Id == corridorId);
        var segment = corridor.RoutedPath!.Segments.ShouldHaveSingleItem().ShouldBeOfType<StraightSegment>();
        segment.StartPoint.Y.ShouldBe(segment.EndPoint.Y);
        segment.LengthMicrometers.ShouldBe(260, 1e-9);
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
