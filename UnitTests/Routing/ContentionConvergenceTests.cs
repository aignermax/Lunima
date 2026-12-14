using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_Core.Routing.Snapshots;
using CAP.Avalonia.Services.AgentBridge.Tools.Inspect;
using UnitTests.Helpers;
using Shouldly;
using Xunit;

namespace UnitTests.Routing;

/// <summary>Blocked display geometry must not reserve routing corridors.</summary>
public class ContentionConvergenceTests
{
    [Fact]
    public void CachedBlockedWire_DoesNotOccupyItsStraightCorridor()
    {
        var (manager, router) = CreateScene(1);
        var wire = manager.Connections.Single();

        router.PathfindingGrid!.GetWaveguideGeometries().ShouldBeEmpty();
        var route = router.Route(wire.StartPin, wire.EndPin);

        route.IsBlockedFallback.ShouldBeFalse();
        route.TotalLengthMicrometers.ShouldBe(280, 0.001);
    }

    [Fact]
    public void ManyIndependentFailures_ConvergeAcrossBoundedPasses()
    {
        var (manager, router) = CreateScene(20);
        foreach (int expected in new[] { 8, 16, 20 })
        {
            manager.RepairContentionBlockedWires();
            manager.LastContentionRepairAttemptCount.ShouldBeLessThanOrEqualTo(8);
            manager.Connections.Count(c => !c.IsBlockedFallback).ShouldBe(expected);
            router.PathfindingGrid!.GetWaveguideGeometries().Count.ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrozenDisplayGeometry_DoesNotBecomeAComponentObstacle(bool placeholder)
    {
        var (manager, router) = CreateScene(1);
        var wire = manager.Connections.Single();
        var path = wire.RoutedPath!.DeepCopy();
        path.IsBlockedFallback = !placeholder;
        path.IsPlaceholderGeometry = placeholder;
        var group = new ComponentGroup("unrouted");
        group.AddInternalPath(new FrozenWaveguidePath { Path = path });
        router.InitializePathfindingGrid(-50, -50, 400, 100, new[] { group });

        router.Route(wire.StartPin, wire.EndPin).IsBlockedFallback.ShouldBeFalse();
    }

    [Fact]
    public void CachedRoute_RegistersOnlyItsPersistentIdentity()
    {
        var (manager, router) = CreateScene(1);
        var wire = manager.Connections.Single();
        var path = wire.RoutedPath!.DeepCopy();
        path.IsBlockedFallback = false;
        var id = Guid.NewGuid();
        var cached = manager.AddConnectionWithCachedRoute(wire.StartPin, wire.EndPin, path, id);

        cached.Id.ShouldBe(id);
        router.PathfindingGrid!.RemoveWaveguideObstacle(id);
        router.PathfindingGrid.GetWaveguideGeometries().ShouldBeEmpty();
    }

    [Fact]
    public void CancelledRepair_DoesNotChangeBlockedGeometry()
    {
        var (manager, _) = CreateScene(20);
        var paths = manager.Connections.Select(c => c.RoutedPath).ToArray();

        manager.RepairContentionBlockedWires(new CancellationToken(true));

        manager.LastContentionRepairAttemptCount.ShouldBe(0);
        manager.Connections.Select(c => c.RoutedPath).ShouldBe(paths);
    }

    [Fact]
    public void FailureDetails_NameOnlyRoutedBlockers_AndSurviveWorkerSnapshot()
    {
        var (manager, _, _) = ContentionRepairTests.BuildCorridorDetourScene();
        manager.ContentionRepairWorkBudget = 0;
        manager.RecalculateAllTransmissions();
        var failed = manager.Connections.Single(c => c.IsBlockedFallback);
        var routed = manager.Connections.Single(c => !c.IsBlockedFallback);

        failed.RoutedPath!.BlockingConnectionIds.ShouldContain(routed.Id);
        failed.RoutedPath.BlockingConnectionIds.ShouldNotContain(failed.Id);
        DesignDescriber.Describe(failed, false).FailureReason!.ShouldContain(routed.Id.ToString());
        var copy = RouteGeometryValue.Capture(failed.RoutedPath)!.Build();
        copy.BlockingConnectionIds.ShouldBe(failed.RoutedPath.BlockingConnectionIds);
        DesignDescriber.Describe(failed, false).FailureReason!.ShouldContain("fallback geometry");
    }

    [Fact]
    public void FailedCorridor_IsRetriedAfterUnconnectedObstacleMoves()
    {
        var (manager, router) = CreateScene(1);
        var wall = TestComponentFactory.CreatePinlessComponent(120, -50, 20, 140);
        router.PathfindingGrid!.AddComponentObstacle(wall);
        var wire = manager.Connections.Single();
        var isolated = router.Route(wire.StartPin, wire.EndPin);
        isolated.IsBlockedFallback.ShouldBeTrue();
        isolated.FailureReason.ShouldBe(RoutingFailureReason.Unknown);
        isolated.BlockingConnectionIds.ShouldBeEmpty();
        manager.RepairContentionBlockedWires();
        manager.Connections.Single().IsBlockedFallback.ShouldBeTrue();
        manager.RepairContentionBlockedWires();
        manager.LastContentionRepairAttemptCount.ShouldBe(0);

        wall.PhysicalY = 100;
        router.PathfindingGrid.UpdateComponentObstacle(wall);
        manager.RepairContentionBlockedWires();

        manager.Connections.Single().IsBlockedFallback.ShouldBeFalse();
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(40, true)]
    public void ParallelWire_DiagnosisUsesRegisteredWidth(double width, bool blocks)
    {
        var (manager, router) = CreateScene(1);
        var failed = manager.Connections.Single();
        var blockerId = Guid.NewGuid();
        var parallel = new RoutedPath();
        parallel.Segments.Add(new StraightSegment(0, 18, 280, 18, 0));
        router.PathfindingGrid!.AddWaveguideObstacle(blockerId, parallel, width);

        router.RefreshContentionDiagnostics(failed.RoutedPath!, failed.StartPin, failed.EndPin);

        failed.RoutedPath!.BlockingConnectionIds.ShouldBe(blocks ? new[] { blockerId } : Array.Empty<Guid>());
        failed.RoutedPath.FailureReason.ShouldBe(blocks ? RoutingFailureReason.Contention : RoutingFailureReason.Unknown);
        if (blocks)
        {
            DesignDescriber.Describe(failed, false).FailureReason!.ShouldContain(blockerId.ToString());
            DesignDescriber.Describe(failed, false).FailureReason!.ShouldContain("cross or lie near");
        }

        router.PathfindingGrid.RemoveWaveguideObstacle(blockerId);
        router.RefreshContentionDiagnostics(failed.RoutedPath, failed.StartPin, failed.EndPin);
        failed.RoutedPath.BlockingConnectionIds.ShouldBeEmpty();
        failed.RoutedPath.FailureReason.ShouldBe(RoutingFailureReason.Unknown);
    }

    internal static (WaveguideConnectionManager Manager, WaveguideRouter Router) CreateScene(int count)
    {
        var router = new WaveguideRouter { MinBendRadiusMicrometers = 10 };
        router.InitializePathfindingGrid(-50, -50, 400, count * 40 + 50, Array.Empty<Component>());
        var manager = new WaveguideConnectionManager(router) { UseSequentialRouting = true };
        for (int i = 0; i < count; i++)
        {
            var start = new PhysicalPin { ParentComponent = new ComponentGroup("source"),
                OffsetXMicrometers = 0, OffsetYMicrometers = i * 40, AngleDegrees = 0 };
            var end = new PhysicalPin { ParentComponent = new ComponentGroup("target"),
                OffsetXMicrometers = 280, OffsetYMicrometers = i * 40, AngleDegrees = 180 };
            var path = new RoutedPath { IsBlockedFallback = true, FailureReason = RoutingFailureReason.Contention };
            path.Segments.Add(new StraightSegment(0, i * 40, 280, i * 40, 0));
            manager.AddConnectionWithCachedRoute(start, end, path);
        }
        return (manager, router);
    }
}
