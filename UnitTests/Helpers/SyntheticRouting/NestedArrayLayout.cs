using CAP_Core.Components.Core;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// An array of grouped cells nested in one array group (<c>ARRAY{n}</c>): rows of a source
/// sub-group (<c>SRC{r}</c>: feed waveguide into a 2x2 coupler) facing a destination sub-group
/// (<c>DST{r}</c>: 2x2 coupler with a tap) across a 280 µm corridor. Every row's
/// <c>out1 → in1</c> wire is a straight corridor. Vertical bus wires run down through the
/// corridor zone and cross the corridors of rows 1… through crossing chains (crossings flagged
/// as router-placed; the router routes every piece). The 60 µm cells sit at a 65 µm pitch from
/// row 1 on, so the columns are closed walls there: one more wire, from a source's
/// <c>out2</c> to its own destination's <c>in2</c>, is walled in by the buses and stays
/// blocked. Grouping the array freezes all of it inside the array group.
/// </summary>
internal static class NestedArrayLayout
{
    private const string Crossing = "Waveguide Crossing";
    private const double CrossingEdge = 10;

    /// <summary>Corridor length (µm) between a source's outputs and its destination's inputs.</summary>
    public const double CorridorLength = 280;

    /// <summary>Row pitch (µm) from row 1 on: 60 µm cells leave 5 µm gaps, too narrow for a waveguide.</summary>
    public const double RowPitch = 65;

    /// <summary>Rows per array.</summary>
    public const int Rows = 8;

    /// <summary>Vertical bus wires per array; each crosses the corridors of rows 1 … <see cref="Rows"/> - 1.</summary>
    public const int Buses = 3;

    /// <summary>Crossings per array: every bus crosses every corridor below row 0.</summary>
    public const int CrossingsPerArray = Buses * (Rows - 1);

    /// <summary>
    /// Wires frozen in one array: row 0's corridor, the other corridors in <see cref="Buses"/> + 1
    /// pieces each, every bus in <see cref="Rows"/> pieces (feed, between crossings, drain) and
    /// the blocked wire.
    /// </summary>
    public const int WiresPerArray = 1 + (Rows - 1) * (Buses + 1) + Buses * Rows + 1;

    /// <summary>The row whose <c>out2 → in2</c> wire is walled in by the buses.</summary>
    public const int SealedRow = 3;

    private const double SourceWidth = SyntheticCells.BlockWidth;
    private const double TopY = 30;
    private const double BusPitch = 70;
    private const double BusTerminalPitch = 20;

    /// <summary>Extra room (µm) below row 0 for the bus feeds.</summary>
    private const double FeedBand = 70;

    /// <summary>Width (µm) of one array, tap included.</summary>
    public const double ArrayWidth = SourceWidth + CorridorLength + SyntheticCells.BlockWidth;

    /// <summary>Chip height (µm): the rows plus the feed band and a band for the bus drains.</summary>
    public const double ChipHeight = TopY + FeedBand + Rows * RowPitch + 10 + Buses * BusTerminalPitch + 20;

    /// <summary>Top edge (µm) of row <paramref name="row"/>.</summary>
    public static double RowY(int row) => TopY + row * RowPitch + (row > 0 ? FeedBand : 0);

    /// <summary>Builds one array at x = <paramref name="x"/> and groups it as <c>ARRAY{index}</c>.</summary>
    public static async Task<ComponentGroup> BuildArrayAsync(SyntheticCanvas c, int index, double x)
    {
        var before = c.Canvas.Components.Select(vm => vm.Component).ToHashSet();
        var sources = new List<Component>();
        var destinations = new List<Component>();
        for (int row = 0; row < Rows; row++)
        {
            double y = RowY(row);
            var (feed, source) = SyntheticCells.FeedCoupler(c, $"a{index}src{row}", x, y);
            var (destination, tap) = SyntheticCells.CouplerTap(c, $"a{index}dst{row}", x + SourceWidth + CorridorLength, y);
            await c.Canvas.RecalculateRoutesAsync();
            c.Group($"SRC{row}", new[] { feed, source });
            c.Group($"DST{row}", new[] { destination, tap });
            sources.Add(source);
            destinations.Add(destination);
        }
        WireCorridorsAndBuses(c, index, x, sources, destinations);
        await c.Canvas.RecalculateRoutesAsync();
        c.Wire(sources[SealedRow], "out2", destinations[SealedRow], "in2");
        await c.Canvas.RecalculateRoutesAsync();
        var members = c.Canvas.Components.Select(vm => vm.Component).Where(m => !before.Contains(m)).ToList();
        return c.Group($"ARRAY{index}", members);
    }

    /// <summary>
    /// Places the bus crossings on the corridors of rows 1… and wires corridors and buses
    /// piece by piece; row 0's corridor stays one straight wire. Bus feeds (west-facing pins,
    /// in the band below row 0) and drains (below the last row) are staggered so no bus runs
    /// through another bus's terminal.
    /// </summary>
    private static void WireCorridorsAndBuses(SyntheticCanvas c, int index, double x,
                                              List<Component> sources, List<Component> destinations)
    {
        c.Wire(sources[0], "out1", destinations[0], "in1");
        var crossings = new Component[Buses, Rows];
        for (int row = 1; row < Rows; row++)
        {
            double corridorY = RowY(row) + 26;
            for (int bus = 0; bus < Buses; bus++)
            {
                var crossing = c.Place(Crossing, $"a{index}x{bus}_{row}", BusX(x, bus) - CrossingEdge / 2, corridorY - CrossingEdge / 2);
                crossing.IsInsertedCrossing = true;
                crossings[bus, row] = crossing;
            }
            c.Wire(sources[row], "out1", crossings[0, row], "port 1");
            for (int bus = 1; bus < Buses; bus++)
                c.Wire(crossings[bus - 1, row], "port 2", crossings[bus, row], "port 1");
            c.Wire(crossings[Buses - 1, row], "port 2", destinations[row], "in1");
        }
        for (int bus = 0; bus < Buses; bus++)
        {
            double busX = BusX(x, bus);
            var feed = c.Place(SyntheticCells.Straight, $"a{index}bus{bus}_feed", busX + 30, RowY(0) + 70 + bus * BusTerminalPitch);
            double drainY = RowY(Rows - 1) + 70 + (Buses - 1 - bus) * BusTerminalPitch;
            var drain = c.Place(SyntheticCells.Straight, $"a{index}bus{bus}_drain", busX + 30, drainY);
            c.Wire(feed, "a0", crossings[bus, 1], "port 3");
            for (int row = 2; row < Rows; row++)
                c.Wire(crossings[bus, row - 1], "port 4", crossings[bus, row], "port 3");
            c.Wire(crossings[bus, Rows - 1], "port 4", drain, "a0");
        }
    }

    private static double BusX(double x, int bus) => x + SourceWidth + (bus + 1) * BusPitch;
}
