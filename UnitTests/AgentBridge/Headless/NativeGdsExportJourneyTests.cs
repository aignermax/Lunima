using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.NativeGdsExport;
using CAP.Avalonia.ViewModels.Export.NativeGds;
using CAP_Core.Export;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// End-to-end native GDS export of shipped and imported designs through the agent tool and
/// the menu view-model, read back with the import path's GDS reader.
/// </summary>
public class NativeGdsExportJourneyTests
{
    private const string MziExample = "Mach-Zehnder Interferometer.lun";

    private static string RepoFile(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ConnectAPICPro.sln")))
            directory = directory.Parent;
        return Path.Combine(new[] { directory!.FullName }.Concat(parts).ToArray());
    }

    private static string TempDirectory() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-native-gds-" + Guid.NewGuid().ToString("N"))).FullName;

    private static async Task<HeadlessAgentSession> OpenMzi()
    {
        var session = HeadlessAgentSession.Create(TextWriter.Null);
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(examples, MziExample));
        return session;
    }

    private static async Task<JsonElement> ExportNative(HeadlessAgentSession session, string path)
    {
        var args = JsonDocument.Parse(JsonSerializer.Serialize(new { path })).RootElement.Clone();
        var result = await session.Catalog.InvokeAsync("export_gds_native", args);
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return JsonDocument.Parse(result.Content[0].Text!).RootElement.Clone();
    }

    private static async Task<GdsLibrary> Read(string path)
    {
        await using var stream = File.OpenRead(path);
        return await new GdsReader().ReadAsync(stream);
    }

    [AvaloniaFact]
    public async Task MziExample_ExportsReadableGds_WithEveryPinLabelOnItsNazcaPosition()
    {
        await using var session = await OpenMzi();
        var folder = TempDirectory();
        try
        {
            var path = Path.Combine(folder, "mzi.gds");
            var json = await ExportNative(session, path);

            json.GetProperty("route_polygons").GetInt32().ShouldBeGreaterThan(0);
            var library = await Read(path);
            library.TopCellCandidates.ShouldBe(new[] { "ConnectAPIC_Design" });
            var labels = new GdsCellFlattener(library).Flatten("ConnectAPIC_Design").Texts.Where(t => t.Layer == 1 && t.TextType == 10).ToList();
            var pins = session.Main.Canvas.Components.SelectMany(c => c.Component.PhysicalPins).ToList();
            pins.ShouldNotBeEmpty();
            foreach (var pin in pins)
            {
                var (x, y) = NazcaCoordinateMapper.GetPinNazcaPosition(pin);
                labels.ShouldContain(t => Math.Abs(t.Position.X - x) < 0.0011 && Math.Abs(t.Position.Y - y) < 0.0011,
                    $"{pin.ParentComponent?.Identifier}.{pin.Name} at ({x}, {y})");
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [AvaloniaFact]
    public async Task MziExample_ExportedTwice_IsByteIdentical()
    {
        await using var session = await OpenMzi();
        var folder = TempDirectory();
        try
        {
            await ExportNative(session, Path.Combine(folder, "a.gds"));
            await ExportNative(session, Path.Combine(folder, "b.gds"));

            File.ReadAllBytes(Path.Combine(folder, "b.gds")).ShouldBe(File.ReadAllBytes(Path.Combine(folder, "a.gds")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [AvaloniaFact]
    public async Task ImportedGds_IsEmbeddedAsRealCells_NotPlaceholders()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var source = RepoFile("Tools", "gds-test-data", "gdsfactory_mzi_like.gds");
        var import = await session.Catalog.InvokeAsync("import_gds",
            JsonDocument.Parse(JsonSerializer.Serialize(new { path = source })).RootElement.Clone());
        import.IsError.ShouldBeFalse(import.Content[0].Text);
        var folder = TempDirectory();
        try
        {
            var path = Path.Combine(folder, "imported.gds");
            var json = await ExportNative(session, path);

            json.GetProperty("placeholder_components").GetArrayLength().ShouldBe(0);
            json.GetProperty("embedded_components").GetArrayLength().ShouldBeGreaterThan(0);
            var flat = new GdsCellFlattener(await Read(path)).Flatten("ConnectAPIC_Design");
            flat.Polygons.Count(p => p.Layer == 1 && p.DataType == 0).ShouldBe(4, "the imported MMI, bend and straights");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [AvaloniaFact]
    public async Task MenuViewModel_ExportsOffTheUiThread_AndReportsStatus()
    {
        await using var session = await OpenMzi();
        var exporter = session.Main.ExportMenu.Formats.OfType<NativeGdsExportFormat>().Single().ViewModel;
        var folder = TempDirectory();
        try
        {
            var pending = exporter.ExportToAsync(Path.Combine(folder, "menu.gds"));
            exporter.IsExporting.ShouldBeTrue("the build runs on a worker; the command yields at once");

            var result = (await pending).ShouldNotBeNull();
            exporter.IsExporting.ShouldBeFalse();
            result.ByteCount.ShouldBeGreaterThan(0);
            exporter.LastResult.ShouldBe(result);
            exporter.StatusText.ShouldContain("menu.gds");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [AvaloniaFact]
    public async Task Service_CancelledToken_StopsWithoutWritingAFile()
    {
        await using var session = await OpenMzi();
        var snapshot = NativeGdsSnapshotFactory.Capture(session.Main.Canvas, null, null, null);
        var service = new NativeGdsExportService(new GdsSourceReader());
        var folder = TempDirectory();
        try
        {
            var path = Path.Combine(folder, "cancelled.gds");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            await Should.ThrowAsync<OperationCanceledException>(() => service.ExportAsync(snapshot, path, cancelled.Token));
            File.Exists(path).ShouldBeFalse();
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
