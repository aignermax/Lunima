using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using Shouldly;
using Xunit;

namespace UnitTests.Integration;

/// <summary>
/// Pins the Design Checks findings of every shipped example now that the checks walk into
/// groups at any nesting depth (footprints per child, frozen paths of nested groups,
/// dangling pins inside groups, real group geometry for chip bounds). The run mirrors the
/// Design Checks panel: top-level connections, top-level groups and components, no
/// external-port exemptions, plus the chip-bounds pass. Counts may only change when an
/// example, a template or a check changes on purpose — examples are never edited to silence
/// a check.
/// </summary>
public class ExampleNestedDesignCheckTests
{
    private static readonly Dictionary<string, string> PinnedFindings = new()
    {
        ["EBeam Add-Drop Ring.lun"] = "UnconnectedPin=3",
        ["Length Matching - Fiber Array Fan-In.lun"] = "UnconnectedPin=32",
        ["Two Dies - SOI and SiN Edge-Coupler Link.lun"] = "",
        ["EBeam Mach-Zehnder Interferometer.lun"] = "UnconnectedPin=2",
        ["Mach-Zehnder Interferometer.lun"] = "UnconnectedPin=1",
        ["Two Chiplets - Edge-Coupler Link.lun"] = "",
        ["Optical Interconnect - Chiplet Link.lun"] = "",
    };

    /// <summary>File names of every example listed in the manifest.</summary>
    public static TheoryData<string> ExampleFiles => ExampleFrozenBlockedPathTests.ExampleFiles;

    [Theory]
    [MemberData(nameof(ExampleFiles))]
    public async Task Example_ReportsPinnedDesignCheckFindings(string exampleFileName)
    {
        var (canvas, fileOps, _) = await MziFringeAnalysis.LoadExample(exampleFileName);
        await fileOps.PostLoadRouting;

        var connections = canvas.Connections.Select(vm => vm.Connection).ToList();
        var placed = canvas.Components.Select(vm => vm.Component).ToList();
        var validator = new DesignValidator();
        var issues = validator.Validate(connections, placed.OfType<ComponentGroup>(), placed, null, 1550);
        issues.AddRange(validator.ValidateComponentBounds(placed, canvas.ChipMaxX, canvas.ChipMaxY));

        var summary = string.Join(" ", issues
            .GroupBy(i => i.Type.ToString())
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key}={g.Count()}"));

        PinnedFindings.ShouldContainKey(exampleFileName, "pin the Design Checks findings of every new example");
        summary.ShouldBe(PinnedFindings[exampleFileName],
            $"'{exampleFileName}': Design Checks findings changed — update the pin only on purpose. " +
            string.Join(" | ", issues.Where(i => i.Type != DesignIssueType.UnconnectedPin).Take(10).Select(i => i.Description)));
    }
}
