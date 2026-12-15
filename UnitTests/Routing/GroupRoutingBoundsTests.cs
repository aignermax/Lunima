using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.Routing;

/// <summary>
/// The group-edit routing grid covers chip and content, but never grows beyond the cell budget.
/// </summary>
public class GroupRoutingBoundsTests
{
    private const double CellSize = 4.0;
    private const double ChipSize = 5_000;
    private const double Margin = GroupRoutingBounds.ContentMarginMicrometers;
    private static readonly DieOutline Chip = new(0, 0, ChipSize, ChipSize);

    [Fact]
    public void GroupAtReasonableDistance_GetsUnionOfChipAndContent()
    {
        var part = Part(13_000, 1_000);

        var bounds = new GroupRoutingBounds().Compute(Chip, new[] { part }, CellSize);

        ShouldMatch(bounds, new DieOutline(0, 0, part.PhysicalX + part.WidthMicrometers + Margin, ChipSize));
    }

    [Fact]
    public void GroupInsideChip_KeepsChipBounds()
    {
        var bounds = new GroupRoutingBounds().Compute(Chip, new[] { Part(2_000, 2_000) }, CellSize);

        bounds.ShouldBe(Chip);
    }

    [Fact]
    public void GroupFarFromChip_GetsContentBoundsOnly()
    {
        var part = Part(1_000_000, 1_000_000);
        var warnings = new List<string>();

        var bounds = new GroupRoutingBounds(warnings.Add).Compute(Chip, new[] { part }, CellSize);

        ShouldMatch(bounds, new DieOutline(part.PhysicalX - Margin, part.PhysicalY - Margin,
            part.WidthMicrometers + 2 * Margin, part.HeightMicrometers + 2 * Margin));
        warnings.ShouldBeEmpty();
    }

    [Fact]
    public void ContentLargerThanBudget_IsClampedAroundItsCentre_WithWarning()
    {
        var near = Part(0, 0);
        var far = Part(1_000_000, 1_000_000);
        var warnings = new List<string>();

        var bounds = new GroupRoutingBounds(warnings.Add).Compute(Chip, new[] { near, far }, CellSize);

        CellCount(bounds).ShouldBeLessThanOrEqualTo(GroupRoutingBounds.MaxGridCells);
        bounds.CenterX.ShouldBe((near.PhysicalX + far.PhysicalX + far.WidthMicrometers) / 2, 1.0);
        bounds.CenterY.ShouldBe((near.PhysicalY + far.PhysicalY + far.HeightMicrometers) / 2, 1.0);
        warnings.ShouldHaveSingleItem();
    }

    [Fact]
    public void ThinContentLongerThanBudget_IsClampedAlongItsLength()
    {
        var warnings = new List<string>();

        var bounds = new GroupRoutingBounds(warnings.Add)
            .Compute(Chip, new[] { Part(0, 0), Part(1e9, 0) }, CellSize);

        CellCount(bounds).ShouldBeLessThanOrEqualTo(GroupRoutingBounds.MaxGridCells);
        bounds.Width.ShouldBeGreaterThan(0);
        bounds.Height.ShouldBeGreaterThanOrEqualTo(2 * Margin - CellSize, "the short side stays whole");
        warnings.ShouldHaveSingleItem();
    }

    private static void ShouldMatch(DieOutline actual, DieOutline expected)
    {
        const double Tolerance = 1e-6;
        actual.X.ShouldBe(expected.X, Tolerance);
        actual.Y.ShouldBe(expected.Y, Tolerance);
        actual.Right.ShouldBe(expected.Right, Tolerance);
        actual.Bottom.ShouldBe(expected.Bottom, Tolerance);
    }

    private static double CellCount(DieOutline outline) =>
        Math.Ceiling(outline.Width / CellSize) * Math.Ceiling(outline.Height / CellSize);

    private static Component Part(double x, double y)
    {
        var part = TestComponentFactory.CreateFlatStraightWithPhysicalPins($"{x}_{y}");
        part.PhysicalX = x;
        part.PhysicalY = y;
        return part;
    }
}
