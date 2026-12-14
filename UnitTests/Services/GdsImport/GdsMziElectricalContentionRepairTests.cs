using Shouldly;
using Xunit;

namespace UnitTests.Services.GdsImport;

/// <summary>Headless convergence of contention repair on the optical/electrical MZI fixture.</summary>
[Trait("Category", "Slow")]
public class GdsMziElectricalContentionRepairTests
{
    [Fact]
    [Trait("Category", "Heavy")]
    public void MziElectricalFixture_ContentionRepair_Converges()
    {
        var canvas = GdsMziElectricalFixture.SharedMziCanvas;

        canvas.ConnectionManager.LastContentionRepairAcceptCount.ShouldBe(2);
        canvas.Connections.Count(c => c.Connection.IsBlockedFallback).ShouldBe(2,
            "two wires stay blocked (combiner → cross detector, one bond-pad trace) — one fewer than before");
    }
}
