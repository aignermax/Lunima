using Shouldly;
using Xunit;

namespace UnitTests.Routing.CrossingInsertion;

/// <summary>
/// With adaptive crossing insertion on, a move that makes crossing chains stale must not make
/// the design worse: only the dissolved wires are re-routed (no ordering cascade over the
/// whole design), crossings come back only where a wire needs one, and no wire that was fine
/// is pushed through new crossings to make room. Before this, such a move re-routed the whole
/// design several times over and ended with more crossings and blocked wires than it started with.
/// </summary>
public class AdaptiveCrossingRerouteTests
{
    [Fact]
    [Trait("Category", "Slow")]
    [Trait("Category", "Heavy")]
    public async Task MeshMove_ReroutesOnlyTheDissolvedWires_WithoutAddingCrossings()
    {
        var scenario = await CrossingMeshScenario.LoadAsync(adaptive: true, sealedWireFixture: true);
        int crossingsBefore = scenario.Crossings().Count;
        var sealedWire = scenario.Manager.Connections.Single(c => c.IsBlockedFallback);

        await scenario.MoveAndRouteAsync(scenario.GroupToMove());

        scenario.Manager.LastRoutingPassTimings!.OrderingAttempts.ShouldBe(0,
            "dissolved wires are re-routed on their own, not by re-routing the whole design");
        scenario.Crossings().Count.ShouldBeLessThanOrEqualTo(crossingsBefore);
        scenario.Manager.Connections.Where(c => c.IsBlockedFallback).ShouldBe(new[] { sealedWire },
            "every dissolved wire finds its way again; only the wire no crossing chain can reach stays blocked");
        scenario.Canvas.Connections.Select(vm => vm.Connection)
            .ShouldBe(scenario.Manager.Connections, ignoreOrder: true);
    }
}
