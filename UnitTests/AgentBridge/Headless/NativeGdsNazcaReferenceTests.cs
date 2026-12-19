using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.NativeGdsExport;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Import.Gds;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// The native GDS routes of reference designs against coordinates Nazca drew for the same
/// designs (<c>Reference/nazca_native_reference.json</c>, recorded by
/// <c>scripts/generate_native_gds_reference.py</c>). Runs without Python: every sampled Nazca route
/// vertex must lie on a native route outline of the same layer, and the route area per layer must
/// agree. Nazca's own default cross-section (1111/0 at 1.0 µm, issue #1865) is replaced by the
/// interconnect width on 1111/0 when the reference is recorded; the native core layer is 1/0.
/// Set <c>LUNIMA_NATIVE_REFERENCE_DIR</c> to write the Nazca scripts the generator needs.
/// </summary>
public class NativeGdsNazcaReferenceTests
{
    private const string ScriptFolderVariable = "LUNIMA_NATIVE_REFERENCE_DIR";

    /// <summary>
    /// Nazca writes coordinates and angles with two decimals, so chained segments drift by up to
    /// ~0.1 µm over a millimetre-long route; the native writer uses the unrounded canvas geometry.
    /// </summary>
    private const double PointToleranceMicrometers = 0.15;

    private const double AreaRelativeTolerance = 0.01;
    private const string NazcaDefaultCoreLayer = "1111/0";
    private const string WholeScope = "whole";
    private static readonly GdsLayerSpec NativeCoreLayer = NativeGdsLayers.DefaultWaveguide;

    /// <summary>Reference designs: bundled examples and an imported GDS layout.</summary>
    public static TheoryData<string> Designs => new()
    {
        "example:Mach-Zehnder Interferometer.lun",
        "example:Length Matching - Fiber Array Fan-In.lun",
        "example:Two Dies - SOI and SiN Edge-Coupler Link.lun",
        "gds:gdsfactory_mzi_like.gds",
    };

    [AvaloniaTheory]
    [MemberData(nameof(Designs))]
    public async Task NativeRoutes_MatchNazcaReference(string design)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-native-ref-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null,
                s => s.AddSingleton(_ => new UserPreferencesService(Path.Combine(folder, "prefs.json"))));
            var stem = await Open(session, design);
            WriteNazcaScriptIfRequested(session, stem);

            var expected = Reference()[stem];
            var (library, topCell) = await BuildNative(session);
            var polygons = expected.Scope == WholeScope
                ? Routes(new GdsCellFlattener(library).Flatten(topCell).Polygons)
                : RoutePolygons(library, topCell);
            foreach (var (layerKey, reference) in expected.Layers)
            {
                var layer = layerKey == NazcaDefaultCoreLayer ? NativeCoreLayer : Parse(layerKey);
                var native = polygons.Where(p => p.Layer == layer.Layer && p.DataType == layer.DataType).ToList();
                native.Sum(p => Math.Abs(Area(p.Points))).ShouldBe(reference.Area, Math.Max(0.5, reference.Area * AreaRelativeTolerance), $"{stem} {layerKey} area");
                var worst = reference.Points.Max(pt => native.Min(p => DistanceToRing(p.Points, pt[0], pt[1])));
                worst.ShouldBeLessThan(PointToleranceMicrometers, $"{stem} {layerKey}: a Nazca vertex is off the native outline");
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>
    /// The die assembly keeps Nazca's cell hierarchy: per die a cell with its outline whose origin is
    /// the die's lower-left corner, holding a content cell in design coordinates (values from the
    /// Nazca export of the same example).
    /// </summary>
    [AvaloniaFact]
    public async Task DieAssembly_HasNazcasCellPerDieHierarchy()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-native-ref-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null,
                s => s.AddSingleton(_ => new UserPreferencesService(Path.Combine(folder, "prefs.json"))));
            await Open(session, "example:Two Dies - SOI and SiN Edge-Coupler Link.lun");
            var (library, topCell) = await BuildNative(session);

            var dies = library.Cells[topCell].Elements.OfType<GdsReference>().ToDictionary(r => r.CellName, r => r.Offset);
            dies.ShouldBe(new Dictionary<string, GdsPoint> { ["SOI_die"] = new(0, -600), ["SiN_die"] = new(1002, -560) });
            foreach (var (die, content) in new[] { ("SOI_die", new GdsPoint(0, 600)), ("SiN_die", new GdsPoint(-1002, 560)) })
            {
                var cell = library.Cells[die];
                cell.Elements.OfType<GdsReference>().Single().ShouldSatisfyAllConditions(
                    r => r.CellName.ShouldBe(die + "_content"), r => r.Offset.ShouldBe(content));
                var frame = cell.Elements.OfType<GdsPolygon>().Single(p => p.Layer == NativeGdsLayers.DieFrame.Layer);
                (frame.Points.Max(p => p.X), frame.Points.Max(p => p.Y)).ShouldBe((1000.0, 600.0));
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Exports the design the way the menu does and reads the file back with the independent GDS reader.</summary>
    private static async Task<(GdsLibrary Library, string TopCell)> BuildNative(HeadlessAgentSession session)
    {
        var main = session.Main;
        var exporter = session.Services.GetRequiredService<SimpleNazcaExporter>();
        var snapshot = NativeGdsSnapshotFactory.Capture(main.Canvas, main.LeftPanel.AllTemplates,
            exporter.SettingsSource?.Invoke(), main.FileOperations.MetalRoutingSpecProvider?.Invoke(),
            main.FileOperations.WaveguideCoreLayerProvider?.Invoke());
        var (bytes, _) = await session.Services.GetRequiredService<NativeGdsExportService>().BuildAsync(snapshot);
        using var stream = new MemoryStream(bytes);
        return (await new GdsReader().ReadAsync(stream), snapshot.Design.TopCellName);
    }

    /// <summary>Route polygons drawn in the top cell and in die content cells, in design coordinates.</summary>
    private static List<GdsPolygon> RoutePolygons(GdsLibrary library, string topCell)
    {
        var top = library.Cells[topCell];
        var polygons = top.Elements.OfType<GdsPolygon>().ToList();
        foreach (var die in top.Elements.OfType<GdsReference>())
        {
            var content = library.Cells[die.CellName].Elements.OfType<GdsReference>()
                .FirstOrDefault(r => r.CellName.EndsWith("_content", StringComparison.Ordinal));
            if (content == null)
                continue;
            var (dx, dy) = (die.Offset.X + content.Offset.X, die.Offset.Y + content.Offset.Y);
            polygons.AddRange(library.Cells[content.CellName].Elements.OfType<GdsPolygon>()
                .Select(p => p with { Points = p.Points.Select(q => new GdsPoint(q.X + dx, q.Y + dy)).ToArray() }));
        }
        return Routes(polygons);
    }

    private static List<GdsPolygon> Routes(IEnumerable<GdsPolygon> polygons) => polygons
        .Where(p => !(p.Layer == NativeGdsLayers.DieFrame.Layer && p.DataType == NativeGdsLayers.DieFrame.DataType)).ToList();

    private static async Task<string> Open(HeadlessAgentSession session, string design)
    {
        var colon = design.IndexOf(':');
        var (kind, name) = (design[..colon], design[(colon + 1)..]);
        if (kind == "gds")
        {
            var args = JsonDocument.Parse(JsonSerializer.Serialize(new { path = RepoFile("Tools", "gds-test-data", name) })).RootElement.Clone();
            var result = await session.Catalog.InvokeAsync("import_gds", args);
            result.IsError.ShouldBeFalse(result.Content[0].Text);
        }
        else
        {
            await session.OpenDesignAsync(RepoFile("examples", name));
        }
        return new string(Path.GetFileNameWithoutExtension(name).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
    }

    private static void WriteNazcaScriptIfRequested(HeadlessAgentSession session, string stem)
    {
        var target = Environment.GetEnvironmentVariable(ScriptFolderVariable);
        if (string.IsNullOrEmpty(target))
            return;
        var main = session.Main;
        var script = session.Services.GetRequiredService<SimpleNazcaExporter>().Export(main.Canvas,
            metalSpec: main.FileOperations.MetalRoutingSpecProvider?.Invoke(), library: main.LeftPanel.AllTemplates, designName: stem);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(target).FullName, stem + "_nazca.py"), script);
    }

    private static GdsLayerSpec Parse(string key)
    {
        var parts = key.Split('/');
        return new GdsLayerSpec(int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static double Area(IReadOnlyList<GdsPoint> ring)
    {
        var sum = 0.0;
        for (var i = 0; i < ring.Count; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
            sum += a.X * b.Y - b.X * a.Y;
        }
        return sum / 2;
    }

    private static double DistanceToRing(IReadOnlyList<GdsPoint> ring, double x, double y)
    {
        var best = double.MaxValue;
        for (var i = 0; i < ring.Count; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var lengthSquared = dx * dx + dy * dy;
            var t = lengthSquared == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / lengthSquared, 0, 1);
            best = Math.Min(best, Math.Sqrt(Math.Pow(a.X + t * dx - x, 2) + Math.Pow(a.Y + t * dy - y, 2)));
        }
        return best;
    }

    private sealed record ReferenceLayer(double Area, double[][] Points);

    private sealed record ReferenceDesign(string Scope, Dictionary<string, ReferenceLayer> Layers);

    private static Dictionary<string, ReferenceDesign> Reference()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Export", "NativeGds", "Reference", "nazca_native_reference.json");
        return JsonSerializer.Deserialize<Dictionary<string, ReferenceDesign>>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    private static string RepoFile(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ConnectAPICPro.sln")))
            directory = directory.Parent;
        return Path.Combine(new[] { directory!.FullName }.Concat(parts).ToArray());
    }
}
