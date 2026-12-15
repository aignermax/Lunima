using UnitTests.Helpers;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using Shouldly;
using Xunit;
using Component = CAP_Core.Components.Core.Component;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Integration;

/// <summary>
/// Mutation gate for the component/group footprint overlap check: on the MZI columns
/// fixture, one cell shoved onto another identical cell must surface exactly that
/// pair, the fixture as-is and every shipped example must stand clear.
/// </summary>
public class ComponentFootprintOverlapExampleTests
{
    [Fact]
    public async Task MziColumns_LoadsWithoutFootprintOverlaps()
    {
        var canvas = await LoadMesh();

        FootprintIssuesOf(canvas).ShouldBeEmpty("the cells must stand clear of each other as saved");
    }

    [Fact]
    public async Task MziColumns_CellShovedOntoItsTwin_ReportsExactlyThatPair()
    {
        var canvas = await LoadMesh();
        var groups = ExampleCanvasLoader.GroupsOf(canvas);
        var target = groups[0];
        var twin = groups.Skip(1).First(g => g.ChildComponents.Count == target.ChildComponents.Count);

        twin.MoveGroup(target.PhysicalX - twin.PhysicalX, target.PhysicalY - twin.PhysicalY);

        // Groups are compared child by child, so every clashing child pair is reported — and nothing else.
        var issues = FootprintIssuesOf(canvas);
        issues.ShouldNotBeEmpty("the shove must be reported");
        issues.ShouldAllBe(i => i.Description.Contains($"'{target.GroupName}/") && i.Description.Contains($"'{twin.GroupName}/"),
            "only children of the shoved pair may overlap");
    }

    [Fact]
    public async Task EveryShippedExample_ReportsZeroFootprintOverlaps()
    {
        var findings = new List<string>();

        foreach (var examplePath in Directory.GetFiles(
                     ExampleDesignFilesTests.ExamplesDirectory(), "*.lun"))
        {
            var canvas = await ExampleCanvasLoader.LoadCanvas(examplePath);
            foreach (var issue in FootprintIssuesOf(canvas))
            {
                findings.Add($"{Path.GetFileName(examplePath)}: {issue.Description}");
            }
        }

        findings.ShouldBeEmpty(
            "a shipped example with overlapping footprints is a real finding: "
            + string.Join("; ", findings));
    }

    /// <summary>Loads the MZI columns fixture through the real load path.</summary>
    private static async Task<DesignCanvasViewModel> LoadMesh()
    {
        var canvas = new DesignCanvasViewModel();
        var fileOps = ExampleCanvasLoader.CreateFileOperations(canvas);
        (await fileOps.LoadDesignFromPathAsync(await RoutingFixtures.PathAsync(RoutingFixture.MziColumns)))
            .ShouldBeTrue("the columns fixture must load");
        await fileOps.PostLoadRouting;
        return canvas;
    }

    /// <summary>Runs the footprint check over the canvas's top-level placed items.</summary>
    private static List<DesignIssue> FootprintIssuesOf(DesignCanvasViewModel canvas)
    {
        var items = canvas.Components.Select(c => c.Component).ToList();
        return new ComponentFootprintOverlapChecker().DetectOverlaps(items);
    }
}
