using CAP_Core.Routing.CrossingInsertion;
using Shouldly;
using Xunit;

namespace UnitTests.Routing.CrossingInsertion;

/// <summary>
/// Undo never lies: the re-route after a move takes out the router-placed crossings whose
/// wires went stale (and may place new ones), and undoing the move must bring the design
/// back exactly — same crossings, connections, blocked wires and components as before it.
/// A redo makes the same changes again: it keeps and drops the same crossings, and the
/// crossings its re-route places anew are fresh components in the same number.
/// </summary>
public class CrossingUndoTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Slow")]
    [Trait("Category", "Heavy")]
    public async Task MoveUndoRedo_RestoresTheExactCrossingState(bool adaptive)
    {
        var scenario = await CrossingMeshScenario.LoadAsync(adaptive, sealedWireFixture: true);
        var group = scenario.GroupToMove();
        var loaded = scenario.State();
        var crossingsAtLoad = scenario.Crossings();

        await scenario.MoveWithCommandAsync(group);
        var moved = scenario.State();
        moved.Crossings.ShouldBeLessThan(loaded.Crossings, "the move makes chains stale (fixture sanity)");

        scenario.Commands.Undo();
        await scenario.Canvas.RecalculateRoutesAsync();

        AssertSame(scenario.State(), loaded, "undo restores the state right after load");
        scenario.Crossings().ShouldBe(crossingsAtLoad, ignoreOrder: true, "the very same crossings come back");
        scenario.Canvas.Connections.Select(vm => vm.Connection)
            .ShouldBe(scenario.Manager.Connections, ignoreOrder: true);

        scenario.Commands.Redo();
        await scenario.Canvas.RecalculateRoutesAsync();

        var redone = scenario.State();
        AssertSameCounts(redone, moved, "redo repeats the move and its re-route");
        redone.Components.Where(c => !IsPlacedBy(c, loaded)).ToHashSet()
            .SetEquals(moved.Components.Where(c => !IsPlacedBy(c, loaded)))
            .ShouldBeTrue("redo keeps and drops the very same components; only re-placed crossings are new");
    }

    private static bool IsPlacedBy(CAP_Core.Components.Core.Component component,
        (int Crossings, int Connections, int Blocked, HashSet<CAP_Core.Components.Core.Component> Components) before) =>
        CrossingComponentCatalog.IsCrossing(component) && !before.Components.Contains(component);

    private static void AssertSame(
        (int Crossings, int Connections, int Blocked, HashSet<CAP_Core.Components.Core.Component> Components) actual,
        (int Crossings, int Connections, int Blocked, HashSet<CAP_Core.Components.Core.Component> Components) expected,
        string because)
    {
        AssertSameCounts(actual, expected, because);
        actual.Components.SetEquals(expected.Components).ShouldBeTrue(because + " (components)");
    }

    private static void AssertSameCounts(
        (int Crossings, int Connections, int Blocked, HashSet<CAP_Core.Components.Core.Component> Components) actual,
        (int Crossings, int Connections, int Blocked, HashSet<CAP_Core.Components.Core.Component> Components) expected,
        string because)
    {
        actual.Crossings.ShouldBe(expected.Crossings, because + " (crossings)");
        actual.Connections.ShouldBe(expected.Connections, because + " (connections)");
        actual.Blocked.ShouldBe(expected.Blocked, because + " (blocked)");
        actual.Components.Count.ShouldBe(expected.Components.Count, because + " (component count)");
    }
}
