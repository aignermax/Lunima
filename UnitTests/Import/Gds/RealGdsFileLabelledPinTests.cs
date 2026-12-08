using CAP_DataAccess.Import.Gds;
using Shouldly;

namespace UnitTests.Import.Gds;

/// <summary>
/// Pins of the fully labelled cells in the real gdsfactory file
/// <c>Tools/gds-test-data/gdsfactory_mzi_like.gds</c>: every port carries a
/// (1,10) label, so each cell must get exactly its labelled pins and no
/// edge-heuristic <c>heur_*</c> pins on its side walls or beside its labelled
/// ends. Stripping the labels from the same geometry must bring the
/// edge-heuristic fallback back.
/// </summary>
public class RealGdsFileLabelledPinTests
{
    private const string TopCell = "gdsfactory_mzi_like";
    private const double PositionToleranceUm = 0.01;

    private static readonly string GdsPath = FindRepoRelative("Tools", "gds-test-data", "gdsfactory_mzi_like.gds");

    [Theory]
    [InlineData("straight_", new[] { "o1", "o2" })]
    [InlineData("mmi1x2_", new[] { "o1", "o2", "o3" })]
    [InlineData("bend_euler_", new[] { "o1", "o2" })]
    public async Task Detect_FullyLabelledCell_ReturnsOnlyItsLabelledPins(string cellPrefix, string[] expected)
    {
        var library = await ReadLibraryAsync();
        var flattener = new GdsCellFlattener(library);
        string cellName = FindCellName(library, cellPrefix);

        var pins = GdsPinDetector.Detect(flattener.Flatten(cellName), flattener.GetBoundingBox(cellName));

        pins.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ShouldBe(expected);
        pins.ShouldAllBe(p => p.Source == DetectedPinSource.Label);
    }

    [Fact]
    public async Task Explode_FullyLabelledDrafts_CarryNoHeuristicPins()
    {
        var library = await ReadLibraryAsync();

        var result = await GdsHierarchyImporter.ImportAsync(library, TopCell, new GdsHierarchyImportOptions());

        AssertExactPins(result, "straight_", "o1", "o2");
        AssertExactPins(result, "mmi1x2_", "o1", "o2", "o3");
        AssertExactPins(result, "bend_euler_", "o1", "o2");
        result.ImportedCellDrafts.SelectMany(d => d.Pins).Count().ShouldBe(7);
    }

    [Fact]
    public async Task Detect_StraightWithLabelsStripped_KeepsEdgeHeuristicFallbackAtThePortFaces()
    {
        var library = await ReadLibraryAsync();
        var flattener = new GdsCellFlattener(library);
        string cellName = FindCellName(library, "straight_");
        var flattened = flattener.Flatten(cellName);
        var bbox = flattener.GetBoundingBox(cellName);
        var labelled = GdsPinDetector.Detect(flattened, bbox)
            .Where(p => p.Source == DetectedPinSource.Label).ToList();
        labelled.Count.ShouldBe(2);
        flattened.Texts.Clear();

        var pins = GdsPinDetector.Detect(flattened, bbox);

        pins.Count.ShouldBe(2);
        pins.ShouldAllBe(p => p.Source == DetectedPinSource.EdgeHeuristic);
        foreach (var labelPin in labelled)
        {
            pins.ShouldContain(p =>
                Math.Abs(p.XUm - labelPin.XUm) < PositionToleranceUm
                && Math.Abs(p.YUm - labelPin.YUm) < PositionToleranceUm
                && Math.Abs(p.AngleDegrees - labelPin.AngleDegrees) < PositionToleranceUm,
                $"no heuristic pin at the face of label '{labelPin.Name}'");
        }
    }

    private static void AssertExactPins(GdsCircuitImport result, string draftNamePrefix, params string[] expected)
    {
        var draft = result.ImportedCellDrafts.Single(d => d.CellName.StartsWith(draftNamePrefix, StringComparison.Ordinal));
        draft.Pins.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            .ShouldBe(expected, $"draft {draft.CellName}: pin names");
        draft.Pins.ShouldAllBe(p => p.Source == DetectedPinSource.Label);
    }

    private static async Task<GdsLibrary> ReadLibraryAsync()
    {
        File.Exists(GdsPath).ShouldBeTrue($"Reference file missing: {GdsPath}");
        await using var stream = File.OpenRead(GdsPath);
        return await new GdsReader().ReadAsync(stream);
    }

    private static string FindCellName(GdsLibrary library, string namePrefix) =>
        library.Cells.Values.Single(c => c.Name.StartsWith(namePrefix, StringComparison.Ordinal)).Name;

    private static string FindRepoRelative(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Tools", "gds-test-data")))
            dir = dir.Parent;
        if (dir == null)
            throw new InvalidOperationException("Could not locate repository root");
        return Path.Combine(new[] { dir.FullName }.Concat(segments).ToArray());
    }
}
