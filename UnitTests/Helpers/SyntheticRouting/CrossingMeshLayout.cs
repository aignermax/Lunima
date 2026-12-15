using CAP_Core.Components.Core;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// Two facing columns of grouped solid blocks — fed couplers (SRC0…) on the left, couplers
/// with a tap (DST0…) on the right — wired <c>out1 → in1</c> in a permutation that reverses
/// every block of rows. The 60 µm blocks sit at a 65 µm pitch from 5 µm below the chip edge
/// to 5 µm above the other, so each column is a closed wall: every pair of wires inside a
/// block has to swap sides in the corridor between the columns, and the crossing pass
/// connects them through chains of waveguide crossings.
/// </summary>
internal static class CrossingMeshLayout
{
    /// <summary>Left column x (µm).</summary>
    public const double LeftX = 100;

    /// <summary>Free corridor (µm) between the source outputs and the destination inputs.</summary>
    public const double CorridorWidth = 700;

    /// <summary>Row pitch (µm): 5 µm gaps, too narrow for a waveguide with its clearance.</summary>
    public const double RowPitch = SyntheticCells.BlockHeight + 5;

    /// <summary>First row's y (µm): 5 µm below the chip edge.</summary>
    public const double TopY = 5;

    /// <summary>Chip width (µm) that holds both columns with a margin.</summary>
    public const double ChipWidth = LeftX + 2 * SyntheticCells.BlockWidth + CorridorWidth + 100;

    /// <summary>How far (µm) the tail row's destination sits below its source, so its wire bends twice.</summary>
    public const double TailDrop = 20;

    /// <summary>
    /// Chip height (µm) for <paramref name="rows"/> rows, plus the tail row of
    /// <see cref="MeshWire.TailWire"/>: the last row ends 5 µm above the edge.
    /// </summary>
    public static double ChipHeight(int rows, MeshWire extra = MeshWire.None) =>
        TopY + (rows - 1) * RowPitch + SyntheticCells.BlockHeight + 5 + (extra == MeshWire.TailWire ? RowPitch + TailDrop : 0);

    /// <summary>The row a left row's wire ends at: rows are reversed inside each block.</summary>
    public static int Target(int row, int block) => row / block * block + (block - 1 - row % block);

    /// <summary>
    /// Builds the columns, wires <c>SRC(r).out1 → DST(Target(r)).in1</c>, routes and runs the
    /// crossing pass, then adds the <paramref name="extra"/> wire (see <see cref="MeshWire"/>).
    /// </summary>
    public static async Task BuildAsync(SyntheticCanvas c, int rows, int block, MeshWire extra = MeshWire.None, int sealedRow = 0)
    {
        int placed = extra == MeshWire.TailWire ? rows + 1 : rows;
        var sources = new List<Component>();
        var destinations = new List<Component>();
        double rightX = LeftX + SyntheticCells.BlockWidth + CorridorWidth;
        for (int row = 0; row < placed; row++)
        {
            double y = TopY + row * RowPitch;
            var (feed, source) = SyntheticCells.FeedCoupler(c, $"src{row}", LeftX, y);
            var (destination, tap) = SyntheticCells.CouplerTap(c, $"dst{row}", rightX, row < rows ? y : y + TailDrop);
            await c.Canvas.RecalculateRoutesAsync();
            c.Group($"SRC{row}", new[] { feed, source });
            c.Group($"DST{row}", new[] { destination, tap });
            sources.Add(source);
            destinations.Add(destination);
        }
        for (int row = 0; row < placed; row++)
            c.Wire(sources[row], "out1", destinations[row < rows ? Target(row, block) : row], "in1");
        await SyntheticFixtureBaker.RouteWithCrossingsAsync(c);
        if (extra == MeshWire.SealedPair)
        {
            c.Wire(sources[sealedRow], "out2", destinations[Target(sealedRow, block)], "in2");
            await SyntheticFixtureBaker.RouteWithCrossingsAsync(c);
        }
        else if (extra == MeshWire.TailWire)
        {
            c.Wire(sources[rows], "out2", destinations[rows - 1], "in2");
            await c.Canvas.RecalculateRoutesAsync();
        }
    }
}

/// <summary>The wire <see cref="CrossingMeshLayout"/> adds after its crossing pass.</summary>
internal enum MeshWire
{
    /// <summary>No extra wire.</summary>
    None,

    /// <summary>
    /// The sealed row's <c>out2 → in2</c>, beside its own crossed <c>out1 → in1</c> on the
    /// same 8 µm pin pairs: no route and no crossing chain reaches it, so it stays blocked even
    /// with adaptive crossing insertion on.
    /// </summary>
    SealedPair,

    /// <summary>
    /// A tail row below the mesh (destination <see cref="CrossingMeshLayout.TailDrop"/> lower,
    /// so its <c>out1 → in1</c> bends twice) whose <c>out2</c> is wired to the last mesh row's
    /// <c>in2</c> without a crossing pass (as with adaptive crossings off): the tail wire and the
    /// mesh chain wall it in, so it stays blocked — with a plain and a chained pin neighbour.
    /// </summary>
    TailWire,
}
