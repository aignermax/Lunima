using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Helpers.SyntheticRouting;
using UnitTests.Integration;

namespace UnitTests.Routing.ConcurrentRecalculation;

/// <summary>Overlapping production passes preserve a linear coupler scene through native save/reload.</summary>
public class ConcurrentRecalculationJourneyTests
{
    private static readonly JsonSerializerOptions GeometryOptions = new() { IncludeFields = true };
    private const double EditedRadius = 20;

    /// <summary>Live topology, obstacle ownership, manual geometry and DRC survive queued recalculations.</summary>
    [AvaloniaFact]
    public async Task Couplers_OverlapRepair_SaveReload_PreservesTopologyGeometryAndChecks()
    {
        var fixture = new SyntheticCanvas(1400, 500);
        var left = SyntheticCells.FeedCoupler(fixture, "left", 100, 100);
        var right = SyntheticCells.FeedCoupler(fixture, "right", 800, 160);
        fixture.Wire(left.Coupler, "out1", right.Feed, "a0");
        var canvas = fixture.Canvas;
        await canvas.RecalculateRoutesAsync();
        var manager = canvas.ConnectionManager;
        manager.Connections.Count.ShouldBe(3);
        var frozen = manager.Connections.Single(c => c.StartPin.ParentComponent == left.Feed);
        frozen.IsRouteFrozen = true;
        var manual = manager.Connections.Single(c => c.StartPin.ParentComponent == left.Coupler);
        manual.Type = WaveguideType.Bend;
        manual.RecalculateTransmission(canvas.Router);
        var corner = BendRadiusEditor.GetBendCorners(manual.GetPathSegments()).First();
        BendRadiusEditor.TryApplyOverride(manual, corner.BendIndex, EditedRadius, out var error).ShouldBeTrue(error);
        await manager.RecalculateAllTransmissionsAsync();
        var before = GroupEditGeometrySnapshot.Capture(canvas);
        var savedGeometry = GeometryState(canvas);
        var topology = Topology(canvas);
        var checks = Findings(canvas);
        checks.ShouldNotBeEmpty("unused coupler ports must remain visible in design checks");
        var originals = manager.Connections.ToArray();
        AssertConsistency(canvas);

        await using (var overlap = new PausedRecalculation(manager))
        {
            await overlap.WaitUntilPaused();
            var second = overlap.Track(manager.RecalculateAllTransmissionsAsync());
            await overlap.AssertContenderQueued();
            overlap.Release();
            (await overlap.First.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
            (await second.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        }

        manager.Connections.ShouldBe(originals, ignoreOrder: true);
        before.AssertPreserved(canvas);
        Topology(canvas).ShouldBe(topology);
        Findings(canvas).ShouldBe(checks);
        AssertConsistency(canvas);
        var path = Path.Combine(Path.GetTempPath(), $"concurrent-couplers-{Guid.NewGuid():N}.lun");
        try
        {
            await MziFringeAnalysis.SaveToFileAsync(ExampleCanvasLoader.CreateFileOperations(canvas), path);
            var (loaded, fileOps, _) = await MziFringeAnalysis.LoadDesignFromPath(path);
            await fileOps.PostLoadRouting;
            (await loaded.ConnectionManager.RecalculateAllTransmissionsAsync()).ShouldBeTrue();

            GeometryState(loaded).ShouldBe(savedGeometry);
            Topology(loaded).ShouldBe(topology);
            Findings(loaded).ShouldBe(checks);
            var restoredManual = loaded.ConnectionManager.Connections.Single(c => Key(c) == Key(manual));
            restoredManual.Type.ShouldBe(WaveguideType.Bend);
            restoredManual.BendRadiusOverrides[corner.BendIndex].ShouldBe(EditedRadius);
            AssertConsistency(loaded);
        }
        finally { File.Delete(path); }
    }

    private static void AssertConsistency(DesignCanvasViewModel canvas)
    {
        var connections = canvas.ConnectionManager.Connections;
        connections.Select(c => c.Id).Distinct().Count().ShouldBe(connections.Count);
        canvas.Connections.Select(c => c.Connection).ShouldBe(connections, ignoreOrder: true);
        var pins = canvas.Components.SelectMany(c => c.Component.PhysicalPins).ToHashSet();
        foreach (var connection in connections)
        {
            pins.ShouldContain(connection.StartPin);
            pins.ShouldContain(connection.EndPin);
            connection.FrozenPathStillMatchesPins().ShouldBeTrue();
            connection.IsPathValid.ShouldBeTrue();
            connection.IsBlockedFallback.ShouldBeFalse();
            canvas.Router.IsPathBlockedByComponents(connection.RoutedPath!.Segments,
                new[] { connection.StartPin, connection.EndPin }).ShouldBeFalse();
        }
        var grid = canvas.Router.PathfindingGrid!;
        grid.GetWaveguideGeometries().Select(Geometry).Order()
            .ShouldBe(connections.Select(c => Geometry(c.RoutedPath!.Segments)).Order());
        var rebuilt = new CAP_Core.Routing.AStarPathfinder.PathfindingGrid(
            grid.MinX, grid.MinY, grid.MaxX, grid.MaxY, grid.CellSizeMicrometers, grid.ObstaclePaddingMicrometers);
        rebuilt.RebuildFromComponents(canvas.Components.Select(c => c.Component));
        foreach (var connection in connections)
            rebuilt.AddWaveguideObstacle(connection.Id, connection.RoutedPath!, canvas.ConnectionManager.WaveguideWidthMicrometers);
        grid.CaptureCellStates().ShouldBe(rebuilt.CaptureCellStates(), "live obstacle raster must match the final routes");
    }

    private static string[] Topology(DesignCanvasViewModel canvas) =>
        canvas.Components.SelectMany(c => c.Component.PhysicalPins).Select(pin =>
            $"{pin.ParentComponent.Identifier}/{pin.Name}:" + string.Join(",", canvas.ConnectionManager.Connections
                .Where(c => c.StartPin == pin || c.EndPin == pin).Select(Key).Order())).Order().ToArray();

    private static string[] Findings(DesignCanvasViewModel canvas) =>
        new DesignValidator().Validate(canvas.ConnectionManager.Connections,
            canvas.Components.Select(c => c.Component).OfType<ComponentGroup>(),
            canvas.Components.Select(c => c.Component).Where(c => c is not ComponentGroup))
            .Select(issue => $"{issue.Type}/{(issue.Connection is {} c ? Key(c) : "")}/{issue.Description}").Order().ToArray();

    private static string Key(WaveguideConnection connection) =>
        $"{connection.StartPin.ParentComponent.Identifier}/{connection.StartPin.Name}->" +
        $"{connection.EndPin.ParentComponent.Identifier}/{connection.EndPin.Name}";

    private static string[] GeometryState(DesignCanvasViewModel canvas) =>
        canvas.ConnectionManager.Connections.Select(c =>
            $"{Key(c)}/{c.Type}/{c.IsRouteFrozen}/{c.IsBlockedFallback}/{Geometry(c.RoutedPath!.Segments)}").Order().ToArray();

    private static string Geometry(IEnumerable<PathSegment> segments) =>
        string.Join(";", segments.Select(segment => JsonSerializer.Serialize(segment, segment.GetType(), GeometryOptions)));
}
