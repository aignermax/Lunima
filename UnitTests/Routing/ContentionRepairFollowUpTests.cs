using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using CAP_Core.Routing.Snapshots;
using Shouldly;
using Xunit;
using static UnitTests.Routing.ContentionConvergenceTests;

namespace UnitTests.Routing;

/// <summary>Repair overhead, live membership, crossing honesty and diagnostic isolation.</summary>
public class ContentionRepairFollowUpTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void SpentBudget_SkipsScenePreparation()
    {
        var (_, router) = CreateScene(1);
        int snapshots = 0;
        var service = new ContentionRepairService(router, () =>
        {
            snapshots++;
            return new();
        }, _ => 2, _ => false) { WorkBudget = 0 };

        service.Run(true);

        snapshots.ShouldBe(0);
        service.AttemptCount.ShouldBe(0);
    }

    [Fact]
    public void LargeBlockedDesign_RepairPreparationIsBounded()
    {
        var (manager, _) = CreateScene(300);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        manager.RepairContentionBlockedWires();
        clock.Stop();

        manager.LastContentionRepairAttemptCount.ShouldBe(8);
        manager.LastContentionRepairAcceptCount.ShouldBe(8);
        manager.Connections.Count(c => c.IsBlockedFallback).ShouldBe(292);
        output.WriteLine($"300-wire repair pass: {clock.Elapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public void DeletedCandidate_IsNotRoutedFromAnEarlierSnapshot()
    {
        var (manager, router) = CreateScene(2);
        var wires = manager.Connections.ToList();
        var deleted = wires[1];
        var original = deleted.RoutedPath;
        int snapshots = 0;
        var service = new ContentionRepairService(router, () =>
        {
            snapshots++;
            return snapshots <= 2 ? wires.ToList() : new() { wires[0] };
        }, _ => 2, _ => false);

        service.Run(true);

        deleted.RoutedPath.ShouldBeSameAs(original);
        router.PathfindingGrid!.GetWaveguideGeometries().Count.ShouldBe(1);
        service.AcceptCount.ShouldBe(1);
    }

    [Fact]
    public void DeletionDuringRouting_DoesNotResurrectObstacleOnRollback()
    {
        var (manager, router) = CreateScene(2);
        var wires = manager.Connections.ToList();
        var deleted = wires[1];
        deleted.RoutedPath!.IsBlockedFallback = false;
        var deletedBefore = deleted.RoutedPath;
        var survivorBefore = RouteGeometryValue.Capture(wires[0].RoutedPath)!;
        router.OnRouteCoarseExpansionsRecorded = _ =>
        {
            wires.Remove(deleted);
            router.PathfindingGrid!.RemoveWaveguideObstacle(deleted.Id);
        };
        var service = new ContentionRepairService(router, () => wires.ToList(), _ => 2, _ => false);
        using var budget = new RouteWorkBudget(long.MaxValue, default);

        service.TryRepairWire(wires[0], [deleted], router.PathfindingGrid!, budget, default).ShouldBeFalse();

        survivorBefore.Matches(wires[0].RoutedPath).ShouldBeTrue();
        deleted.RoutedPath.ShouldBeSameAs(deletedBefore);
        router.PathfindingGrid!.GetWaveguideGeometries().ShouldBeEmpty();
    }

    [Fact]
    public void Rollback_PreservesReplacementWithTheSamePersistentId()
    {
        var (manager, router) = CreateScene(2);
        var blocked = manager.Connections[0];
        var deleted = manager.Connections[1];
        deleted.RoutedPath!.IsBlockedFallback = false;
        var replacementPath = deleted.RoutedPath.DeepCopy();
        WaveguideConnection? replacement = null;
        router.OnRouteCoarseExpansionsRecorded = _ =>
        {
            manager.RemoveConnectionDeferred(deleted);
            replacement = manager.AddConnectionWithCachedRoute(deleted.StartPin, deleted.EndPin,
                replacementPath, deleted.Id);
        };
        using var budget = new RouteWorkBudget(long.MaxValue, default);

        manager.TryRepairContentionWire(blocked, [deleted], router.PathfindingGrid!, budget, default)
            .ShouldBeFalse();

        replacement.ShouldNotBeNull();
        manager.Connections.ShouldContain(replacement);
        replacement.RoutedPath.ShouldBeSameAs(replacementPath);
        router.PathfindingGrid!.GetWaveguideGeometries().Count.ShouldBe(1);
    }

    [Fact]
    public void RepairLeavingExistingSiblingCrossing_IsRejectedAndRestored()
    {
        var (manager, router) = CreateScene(3);
        var wires = manager.Connections.ToList();
        wires[1].RoutedPath!.IsBlockedFallback = false;
        // Cleared raster cells must not hide a crossing from geometric acceptance.
        var crossing = new RoutedPath();
        crossing.Segments.Add(new StraightSegment(140, 20, 140, 60, 90));
        wires[2].ReplaceRoutedPath(crossing);
        wires[2].IsRouteFrozen = true;
        PathIntersectionDetector.Crosses(wires[1].RoutedPath!, crossing).ShouldBeTrue();
        var before = wires.Select(c => RouteGeometryValue.Capture(c.RoutedPath)!).ToArray();
        var service = new ContentionRepairService(router, () => wires.ToList(), _ => 2, _ => false);
        using var budget = new RouteWorkBudget(long.MaxValue, default);

        service.TryRepairWire(wires[0], [wires[1]], router.PathfindingGrid!, budget, default)
            .ShouldBeFalse("an existing crossing cannot silently become a clean route");

        for (int i = 0; i < wires.Count; i++)
            before[i].Matches(wires[i].RoutedPath).ShouldBeTrue();
    }

    [Fact]
    public void DiagnosticIds_DoNotChangeRouteGeometry_ButSurviveSnapshots()
    {
        var (manager, _) = CreateScene(1);
        var path = manager.Connections.Single().RoutedPath!;
        var geometry = RouteGeometryValue.Capture(path)!;
        path.BlockingConnectionIds = [Guid.NewGuid()];

        geometry.Matches(path).ShouldBeTrue();
        RouteGeometryValue.Capture(path)!.Build().BlockingConnectionIds.ShouldBe(path.BlockingConnectionIds);
    }

    [Fact]
    public void PlaceholderContacts_AreNotReportedAsSearchBlockers()
    {
        var (manager, router) = CreateScene(1);
        var wire = manager.Connections.Single();
        var path = wire.RoutedPath!;
        path.IsPlaceholderGeometry = true;
        var obstacle = new RoutedPath();
        obstacle.Segments.Add(new StraightSegment(140, -40, 140, 40, 90));
        router.PathfindingGrid!.AddWaveguideObstacle(Guid.NewGuid(), obstacle, 10);

        router.RefreshContentionDiagnostics(path, wire.StartPin, wire.EndPin);

        path.BlockingConnectionIds.ShouldBeEmpty();
        path.FailureReason.ShouldBe(RoutingFailureReason.Unknown);
    }

}
