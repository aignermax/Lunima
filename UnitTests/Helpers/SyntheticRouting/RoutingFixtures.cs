using System.Collections.Concurrent;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>The synthetic routing fixtures (see <see cref="RoutingFixtures"/>).</summary>
public enum RoutingFixture
{
    /// <summary>One grouped Mach-Zehnder cell, nothing else.</summary>
    SingleMziCell,

    /// <summary>Five grouped Mach-Zehnder cells wired in a row at the top level, no crossings.</summary>
    MziChain,

    /// <summary>
    /// Eight fed couplers facing eight tapped couplers across a corridor, wired in blocks of
    /// four reversed rows; the routes are connected through crossing chains placed by the
    /// production crossing pass. No blocked wire.
    /// </summary>
    CrossingMesh,

    /// <summary>
    /// <see cref="CrossingMesh"/> plus the second wire of one row's 8 µm pin pairs, beside that
    /// row's crossed wire: neither a route nor a crossing chain reaches it, so it stays blocked
    /// even with adaptive crossing insertion on.
    /// </summary>
    CrossingMeshSealedWire,

    /// <summary>
    /// <see cref="CrossingMesh"/> plus a tail row (its wire bends twice) and a wire from the
    /// tail source's second output to the last mesh row's second input, routed without a
    /// crossing pass (as with adaptive crossings off): it stays blocked, with a plain and a
    /// chained pin neighbour and shiftable straights nearby for the repair tools.
    /// </summary>
    CrossingMeshTailWire,

    /// <summary>Sixteen rows of two grouped Mach-Zehnder cells wired in each row: 32 groups, 160 parts, no crossings.</summary>
    MziColumns,

    /// <summary>
    /// Six nested arrays (ARRAY0 far out at x = 6000 µm, ARRAY1–5 left of it) of source and
    /// destination sub-groups with straight corridors, crossing chains and one blocked wire,
    /// all frozen inside the array groups. Large enough that a share link refuses it.
    /// </summary>
    NestedArrays,
}

/// <summary>
/// Synthetic routing fixtures — generic linear photonic layouts (Mach-Zehnder cells, couplers,
/// splitters, crossing chains) built from the Demo PDK, routed and saved through the real
/// save path once per test run. Tests load them through the real load path like any design.
/// </summary>
public static class RoutingFixtures
{
    /// <summary>Number of arrays in <see cref="RoutingFixture.NestedArrays"/>.</summary>
    public const int NestedArrayCount = 6;

    /// <summary>x (µm) of ARRAY0 in <see cref="RoutingFixture.NestedArrays"/>: beyond the 5 mm a fixed group grid used to cover.</summary>
    public const double FarArrayX = 6000;

    /// <summary>Rows per column of <see cref="RoutingFixture.CrossingMesh"/>.</summary>
    public const int MeshRows = 8;

    /// <summary>Rows reversed together in <see cref="RoutingFixture.CrossingMesh"/>.</summary>
    public const int MeshBlock = 4;

    /// <summary>The row whose pin pairs carry the blocked wire of <see cref="RoutingFixture.CrossingMeshSealedWire"/>.</summary>
    public const int SealedRow = 5;


    private static readonly string Directory = Path.Combine(Path.GetTempPath(), $"lunima-routing-fixtures-{Environment.ProcessId}");
    private static readonly ConcurrentDictionary<RoutingFixture, Lazy<Task<string>>> Baked = new();

    static RoutingFixtures()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { System.IO.Directory.Delete(Directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        };
    }

    /// <summary>The saved fixture's path; built on first use, then shared by every test of the run.</summary>
    public static Task<string> PathAsync(RoutingFixture fixture) =>
        Baked.GetOrAdd(fixture, f => new Lazy<Task<string>>(() => Task.Run(() => BakeAsync(f)))).Value;

    private static async Task<string> BakeAsync(RoutingFixture fixture)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var path = Path.Combine(Directory, $"{fixture}.lun");
        switch (fixture)
        {
            case RoutingFixture.SingleMziCell:
                await SyntheticFixtureBaker.BakeAsync(path, MziGridLayout.ChipWidth(1), MziGridLayout.ChipHeight(1),
                    c => MziGridLayout.BuildAsync(c, 1, 1));
                break;
            case RoutingFixture.MziChain:
                await SyntheticFixtureBaker.BakeAsync(path, MziGridLayout.ChipWidth(5), MziGridLayout.ChipHeight(1),
                    c => MziGridLayout.BuildAsync(c, 1, 5));
                break;
            case RoutingFixture.CrossingMesh:
            case RoutingFixture.CrossingMeshSealedWire:
            case RoutingFixture.CrossingMeshTailWire:
                var extra = fixture switch
                {
                    RoutingFixture.CrossingMeshSealedWire => MeshWire.SealedPair,
                    RoutingFixture.CrossingMeshTailWire => MeshWire.TailWire,
                    _ => MeshWire.None,
                };
                await SyntheticFixtureBaker.BakeAsync(path, CrossingMeshLayout.ChipWidth, CrossingMeshLayout.ChipHeight(MeshRows, extra),
                    c => CrossingMeshLayout.BuildAsync(c, MeshRows, MeshBlock, extra, SealedRow));
                break;
            case RoutingFixture.MziColumns:
                await SyntheticFixtureBaker.BakeAsync(path, MziGridLayout.ChipWidth(2), MziGridLayout.ChipHeight(16),
                    c => MziGridLayout.BuildAsync(c, 16, 2));
                break;
            case RoutingFixture.NestedArrays:
                await SyntheticFixtureBaker.BakeAsync(path, FarArrayX + NestedArrayLayout.ArrayWidth + 200, NestedArrayLayout.ChipHeight,
                    BuildNestedArraysAsync);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(fixture), fixture, null);
        }
        return path;
    }

    private static async Task BuildNestedArraysAsync(SyntheticCanvas c)
    {
        const double LeftArraysX = 200;
        const double ArrayPitch = 1150;
        await NestedArrayLayout.BuildArrayAsync(c, 0, FarArrayX);
        for (int index = 1; index < NestedArrayCount; index++)
            await NestedArrayLayout.BuildArrayAsync(c, index, LeftArraysX + (index - 1) * ArrayPitch);
    }
}
