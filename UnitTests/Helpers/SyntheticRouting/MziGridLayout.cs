namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// Grouped Mach-Zehnder cells (MZI0, MZI1, … row by row) on a grid; inside each row a cell's
/// <c>out1</c> is wired at the top level to the next cell's input — wires that end at leaf pins
/// inside groups, no crossings. One cell alone is a single group and no top-level wire.
/// </summary>
internal static class MziGridLayout
{
    private const double LeftX = 100;
    private const double TopY = 60;
    private const double ColumnGap = 180;
    private const double RowPitch = 140;

    /// <summary>Chip width (µm) for <paramref name="cellsPerRow"/> cells in a row.</summary>
    public static double ChipWidth(int cellsPerRow) => 2 * LeftX + cellsPerRow * (SyntheticCells.MziWidth + ColumnGap);

    /// <summary>Chip height (µm) for <paramref name="rows"/> rows.</summary>
    public static double ChipHeight(int rows) => 2 * TopY + rows * RowPitch;

    /// <summary>Places, routes and groups the cells, then wires each row as a chain.</summary>
    public static async Task BuildAsync(SyntheticCanvas c, int rows, int cellsPerRow)
    {
        var cells = new List<SyntheticCells.MziParts>();
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < cellsPerRow; column++)
                cells.Add(SyntheticCells.Mzi(c, $"mzi{cells.Count}",
                    LeftX + column * (SyntheticCells.MziWidth + ColumnGap), TopY + row * RowPitch));
        await c.Canvas.RecalculateRoutesAsync();
        for (int i = 0; i < cells.Count; i++)
            c.Group($"MZI{i}", cells[i].All);
        for (int i = 0; i < cells.Count; i++)
            if (i % cellsPerRow > 0)
                c.Wire(cells[i - 1].Comb, "out1", cells[i].Feed, "a0");
        await c.Canvas.RecalculateRoutesAsync();
    }
}
