using UnitTests.Helpers;
using System.Collections.ObjectModel;
using System.Text.Json;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_Core;
using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using CAP_Core.Export;
using Shouldly;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Integration;

/// <summary>
/// Issue #1410: after load + post-load routing, <see cref="DesignValidator"/> must report
/// blocked fallback wires both at the top level AND frozen inside groups (recursively).
/// The count is pinned per shipped example and for the nested arrays fixture, whose blocked
/// wires are all frozen inside array groups — DRC-lite used to see only the top-level ones.
/// Counts may only change when the layout or the router changes on purpose. Routes are never
/// edited.
/// </summary>
public class ExampleFrozenBlockedPathTests
{
    private const string ManifestFileName = "examples.json";

    /// <summary>
    /// Pinned total BlockedPath issue count per shipped example (top-level connections
    /// plus frozen group paths; defaults to the top-level-only count of
    /// <c>ExampleLoadRoutingTests.KnownBlockedWires</c> when no entry exists).
    /// </summary>
    private static readonly Dictionary<string, int> KnownBlockedPathCounts = new();

    /// <summary>File names of every example listed in the manifest.</summary>
    public static TheoryData<string> ExampleFiles { get; } = LoadExampleFiles();

    /// <summary>
    /// Blocked paths of the nested arrays: none at the top level, one frozen in each array (the
    /// wire the array's buses wall in, see <see cref="NestedArrayLayout"/>).
    /// </summary>
    private const int NestedArraysBlockedPaths = RoutingFixtures.NestedArrayCount;

    [Theory]
    [MemberData(nameof(ExampleFiles))]
    public Task Example_ReportsPinnedBlockedPathCount(string exampleFileName) =>
        AssertBlockedPathCount(Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), exampleFileName),
            KnownBlockedPathCounts.GetValueOrDefault(exampleFileName));

    [Fact]
    public async Task NestedArrays_ReportTheBlockedPathsFrozenInsideTheArrays() =>
        await AssertBlockedPathCount(await RoutingFixtures.PathAsync(RoutingFixture.NestedArrays), NestedArraysBlockedPaths);

    private static async Task AssertBlockedPathCount(string path, int expected)
    {
        var exampleFileName = Path.GetFileName(path);
        var canvas = new DesignCanvasViewModel();
        var errorConsole = new ErrorConsoleService();
        var fileOps = CreateFileOperations(canvas, errorConsole);

        (await fileOps.OpenDesignAsCopyAsync(path)).ShouldBeTrue($"'{exampleFileName}' must open from the Home screen");
        await fileOps.PostLoadRouting;

        var connections = canvas.Connections.Select(vm => vm.Connection).ToList();
        var groups = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>().ToList();
        var issues = new DesignValidator().Validate(connections, groups);
        var blocked = issues.Where(i => i.Type == DesignIssueType.BlockedPath).ToList();

        blocked.Count.ShouldBe(expected,
            $"'{exampleFileName}': blocked-path count (top-level + frozen in groups) differs from the pinned count — update " +
            $"KnownBlockedPathCounts only when the layout or the router changed on purpose. " +
            $"Blocked: {string.Join(" | ", blocked.Select(b => b.Description))}");
    }

    private static FileOperationsViewModel CreateFileOperations(DesignCanvasViewModel canvas, ErrorConsoleService errorConsole) =>
        new(Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(), new CAP_DataAccess.Persistence.NativeDesign.NativeDesignFileStore(),
            canvas,
            new CommandManager(),
            new SimpleNazcaExporter(),
            new SaxExporter(),
            new ObservableCollection<ComponentTemplate>(TestPdkLoader.LoadAllTemplates()),
            new GdsExportViewModel(new GdsExportService(), new global::CAP_Core.Export.PythonDiscoveryService()),
            new PhotonTorchExportViewModel(Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(), new PhotonTorchExporter(), canvas),
            null!,
            errorConsole: errorConsole);

    private static TheoryData<string> LoadExampleFiles()
    {
        var data = new TheoryData<string>();
        var manifestPath = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), ManifestFileName);
        using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        foreach (var entry in doc.RootElement.GetProperty("examples").EnumerateArray())
            data.Add(entry.GetProperty("file").GetString()!);
        return data;
    }
}
