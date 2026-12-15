namespace UnitTests.Helpers;

/// <summary>
/// Large linear design fixtures for routing, crossing, group-edit and responsiveness tests
/// (copied to <c>TestData/RoutingFixtures/</c> next to the test assembly). They are networks of
/// MMI couplers, splitters, phase shifters and waveguide crossings with cached routes; the
/// shipped examples are too small to exercise crossing chains and contended corridors.
/// </summary>
public static class RoutingFixtureFiles
{
    /// <summary>Grouped coupler network whose routes carry router-placed crossing chains.</summary>
    public const string CrossingChainNetwork = "crossing-chain-network.lun";

    /// <summary>An earlier bake of <see cref="CrossingChainNetwork"/> with one wire sealed in by its neighbours.</summary>
    public const string CrossingChainSealedPin = "crossing-chain-sealed-pin.lun";

    /// <summary>Thirty-two two-level MMI interferometer cells with crossing chains between them.</summary>
    public const string InterferometerMesh = "interferometer-mesh.lun";

    /// <summary>Nested cell groups (cells of hold/storage sub-groups) with contended straight corridors.</summary>
    public const string NestedCellArray = "nested-cell-array.lun";

    /// <summary>One group of two MMI couplers and a phase shifter (a small interferometer cell).</summary>
    public const string SingleCouplerCell = "single-coupler-cell.lun";

    /// <summary>Seven small coupler groups wired at the top level, without crossings.</summary>
    public const string GroupedCouplerChain = "grouped-coupler-chain.lun";

    /// <summary>Absolute path of a fixture in the test output directory.</summary>
    public static string PathOf(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "RoutingFixtures", fileName);
}
