using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Services.GdsImport;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using UnitTests.Integration;
using UnitTests.Services.GdsImport;

namespace UnitTests.UI;

/// <summary>Real labelled GDS ports must survive placement and native persistence unchanged.</summary>
[Collection("LocalizationSingleton")]
public sealed class RealGdsLabelledPortsJourneyTests
{
    private const int ImageWidth = 1200;
    private const int ImageHeight = 600;

    /// <summary>The exploded fixture keeps every instance's exact pin set in a fresh native-design scope.</summary>
    [AvaloniaFact]
    public async Task ExplodedFixture_Save_Reopen_PreservesEveryInstancePin()
    {
        string source = Path.Combine(FindRepository(), "Tools", "gds-test-data", "gdsfactory_mzi_like.gds");
        using var host = new GdsDesignScopeTestHost();
        var outcome = await host.CreateService().ImportAsync(source, "gdsfactory_mzi_like", null, null);
        var canvas = new DesignCanvasViewModel();
        var report = await new GdsPlacementExecutor(canvas, null, () => host.Templates.ToList())
            .ExecuteAsync(GdsPlacementPlan.FromOutcome(outcome));
        report.PlacedCount.ShouldBe(outcome.Instances.Count);
        report.SkippedPlacements.ShouldBeEmpty();
        var before = AssertFixturePins(canvas);
        string saved = Path.Combine(host.GdsCacheDirectory, "exploded.lun");
        await GdsImportJourneyFixture.SaveToFile(GdsImportJourneyFixture.CreateFileOperations(canvas, host), saved);
        using var reopenedHost = new GdsDesignScopeTestHost();
        var reopened = new DesignCanvasViewModel();
        await GdsImportJourneyFixture.LoadFromFile(
            GdsImportJourneyFixture.CreateFileOperations(reopened, reopenedHost), saved);
        AssertFixturePins(reopened).ShouldBe(before);
    }

    private static string[] AssertFixturePins(DesignCanvasViewModel canvas)
    {
        var components = canvas.Components.SelectMany(vm => vm.Component is ComponentGroup group
            ? group.GetAllComponentsRecursive().OfType<Component>() : new[] { vm.Component }).ToList();
        components.ShouldNotBeEmpty();
        foreach (var component in components)
        {
            var expected = component.Identifier.StartsWith("mmi1x2_", StringComparison.Ordinal)
                ? new[] { "o1", "o2", "o3" } : new[] { "o1", "o2" };
            AssertPins(component, expected);
        }
        return components.OrderBy(c => c.Identifier, StringComparer.Ordinal)
            .Select(c => System.Text.Json.JsonSerializer.Serialize(new
            {
                c.Identifier,
                Pins = PinSnapshot(c).Select(p => new { p.Name, p.X, p.Y, p.Angle }),
            })).ToArray();
    }

    /// <summary>Imports the real fixture through the service and reopens its native design in a fresh scope.</summary>
    [AvaloniaTheory]
    [InlineData("straight_", new[] { "o1", "o2" }, 2)]
    [InlineData("mmi1x2_", new[] { "o1", "o2", "o3" }, 5)]
    public async Task Import_Save_Reopen_PreservesExactLabelledPorts(string prefix, string[] expected, int step)
    {
        string repo = FindRepository();
        string source = Path.Combine(repo, "Tools", "gds-test-data", "gdsfactory_mzi_like.gds");
        await using var stream = File.OpenRead(source);
        var library = await new GdsReader().ReadAsync(stream);
        string cellName = library.Cells.Keys.Single(name => name.StartsWith(prefix, StringComparison.Ordinal));
        using var host = new GdsDesignScopeTestHost();
        var outcome = await host.CreateService().ImportAsync(source, cellName,
            new GdsHierarchyImportOptions { Mode = GdsHierarchyImportMode.BlackBox }, null);
        var canvas = new DesignCanvasViewModel();
        var report = await new GdsPlacementExecutor(canvas, null, () => host.Templates.ToList())
            .ExecuteAsync(GdsPlacementPlan.FromOutcome(outcome));
        report.PlacedCount.ShouldBe(1);
        report.SkippedPlacements.ShouldBeEmpty();
        var component = canvas.Components.ShouldHaveSingleItem().Component;
        AssertPins(component, expected);
        var before = PinSnapshot(component);
        Capture(canvas, component, step, prefix, "imported");

        string saved = Path.Combine(host.GdsCacheDirectory, "labelled-ports.lun");
        await GdsImportJourneyFixture.SaveToFile(GdsImportJourneyFixture.CreateFileOperations(canvas, host), saved);
        using var reopenedHost = new GdsDesignScopeTestHost();
        var reopened = new DesignCanvasViewModel();
        await GdsImportJourneyFixture.LoadFromFile(
            GdsImportJourneyFixture.CreateFileOperations(reopened, reopenedHost), saved);
        var restored = reopened.Components.ShouldHaveSingleItem().Component;
        AssertPins(restored, expected);
        PinSnapshot(restored).ShouldBe(before);
        Capture(reopened, restored, step + 1, prefix, "reopened");
    }

    private static void AssertPins(Component component, string[] expected)
    {
        component.PhysicalPins.Select(pin => pin.Name).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(expected);
        component.OutlinePolygons.ShouldNotBeNull().ShouldNotBeEmpty();
    }

    private static (string Name, double X, double Y, double Angle)[] PinSnapshot(Component component) =>
        component.PhysicalPins.OrderBy(pin => pin.Name, StringComparer.Ordinal)
            .Select(pin => (pin.Name, pin.GetAbsolutePosition().x, pin.GetAbsolutePosition().y,
                pin.GetAbsoluteAngle())).ToArray();

    private static void Capture(DesignCanvasViewModel canvas, Component component, int step, string prefix, string state)
    {
        string? output = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(output)) return;
        string directory = Path.Combine(output, "issue-1650");
        Directory.CreateDirectory(directory);
        double width = Math.Max(component.WidthMicrometers * 1.5, component.HeightMicrometers * 3);
        double height = width * ImageHeight / ImageWidth;
        var world = new Rect(component.PhysicalX + (component.WidthMicrometers - width) / 2,
            component.PhysicalY + (component.HeightMicrometers - height) / 2, width, height);
        var scene = new CanvasLabelDeclutterSceneControl(canvas, new CanvasInteractionState(), world)
        {
            Width = ImageWidth, Height = ImageHeight,
        };
        var window = new Window { Width = ImageWidth, Height = ImageHeight, Content = scene };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull();
            ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, $"{step:00}-{prefix}{state}.png"))
                .Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Tools", "gds-test-data")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository fixture directory missing.");
    }
}
