using CAP.Avalonia.Controls.ResponsiveToolbar;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>Priority selection, singleton avoidance and resize hysteresis independent of Avalonia.</summary>
public class ToolbarLayoutTests
{
    private static readonly ToolbarGroupMeasure[] Groups =
        [new(120, 100, 3), new(80, 10, 2), new(60, 40, 2)];

    /// <summary>A fitting strip needs no overflow affordance.</summary>
    [Fact]
    public void EverythingFitsWithoutOverflow() =>
        ToolbarLayout.Calculate(260, Groups, 30).ShouldBeEmpty();

    /// <summary>Lower-priority groups yield before primary actions.</summary>
    [Fact]
    public void LowestPriorityGroupYieldsFirst() =>
        ToolbarLayout.Calculate(220, Groups, 30).ShouldBe(new[] { 1 }, ignoreOrder: true);

    /// <summary>A lone action is its own entry point.</summary>
    [Fact]
    public void SingleActionNeverCreatesAMenu() =>
        ToolbarLayout.Calculate(20, [new(30, 1, 1)], 30).ShouldBeEmpty();

    /// <summary>The solitary overflow candidate stays inline while a multi-action group yields.</summary>
    [Fact]
    public void SingleOverflowActionDisplacesAnotherGroupInsteadOfCreatingOneItemMenu()
    {
        ToolbarGroupMeasure[] groups = [new(120, 100, 3), new(50, 10, 1), new(80, 40, 2)];
        var result = ToolbarLayout.Calculate(240, groups, 30);
        result.ShouldNotContain(1, "the solitary item stays inline");
        result.Sum(i => groups[i].ItemCount).ShouldBeGreaterThan(1);
        (groups.Where((_, i) => !result.Contains(i)).Sum(g => g.Width) + 30).ShouldBeLessThanOrEqualTo(240);
    }

    /// <summary>An oversized solitary candidate also yields when its replacement cannot free enough space.</summary>
    [Fact]
    public void SingletonReplacementMustStillFitWithinAvailableWidth()
    {
        ToolbarGroupMeasure[] groups = [new(200, 10, 1), new(50, 100, 2)];
        var result = ToolbarLayout.Calculate(100, groups, 20);
        result.ShouldBe(new[] { 0, 1 }, ignoreOrder: true);
        (groups.Where((_, i) => !result.Contains(i)).Sum(g => g.Width) + 20).ShouldBeLessThanOrEqualTo(100);
    }

    /// <summary>Two individual actions share overflow when neither can fit beside its entry point.</summary>
    [Fact]
    public void TwoSingleActionsStillFitWithoutAOneItemMenu()
    {
        ToolbarLayout.Calculate(70, [new(40, 100, 1), new(40, 10, 1)], 30)
            .ShouldBe(new[] { 0, 1 }, ignoreOrder: true);
    }

    /// <summary>Expansion needs spare space; shrinking still removes groups immediately.</summary>
    [Fact]
    public void HysteresisRequiresRecoverySpaceButNeverDelaysCollapse()
    {
        var collapsed = ToolbarLayout.Calculate(250, Groups, 30);
        ToolbarLayout.Calculate(260, Groups, 30, collapsed, 12).ShouldBe(collapsed, ignoreOrder: true);
        ToolbarLayout.Calculate(271, Groups, 30, collapsed, 12).ShouldBe(collapsed, ignoreOrder: true);
        ToolbarLayout.Calculate(272, Groups, 30, collapsed, 12).ShouldBeEmpty();
        ToolbarLayout.Calculate(150, Groups, 30, collapsed, 12).Count.ShouldBeGreaterThan(collapsed.Count);
    }

    /// <summary>Repeated measurements preserve visible groups even without recovery space.</summary>
    [Theory]
    [InlineData(210)]
    [InlineData(220)]
    [InlineData(150)]
    public void RepeatedMeasurementsAtSameWidthPreserveLayout(double availableWidth)
    {
        var expected = ToolbarLayout.Calculate(availableWidth, Groups, 30);
        var previous = expected;
        for (var measurement = 0; measurement < 5; measurement++)
        {
            previous = ToolbarLayout.Calculate(availableWidth, Groups, 30, previous, 12);
            previous.ShouldBe(expected, ignoreOrder: true);
        }
    }

    /// <summary>Singleton avoidance remains stable when a different group supplies the overflow menu.</summary>
    [Fact]
    public void RepeatedMeasurementPreservesSingletonReplacement()
    {
        ToolbarGroupMeasure[] groups = [new(120, 100, 3), new(50, 10, 1), new(80, 40, 2)];
        var previous = ToolbarLayout.Calculate(240, groups, 30);
        previous.ShouldBe(new[] { 2 }, ignoreOrder: true);
        ToolbarLayout.Calculate(240, groups, 30, previous, 12).ShouldBe(previous, ignoreOrder: true);
    }

    /// <summary>Partial recovery needs a reserve, while visible groups use the full available width.</summary>
    [Fact]
    public void RecoveryMarginAppliesOnlyToReturningGroups()
    {
        var collapsed = ToolbarLayout.Calculate(150, Groups, 30);
        ToolbarLayout.Calculate(221, Groups, 30, collapsed, 12).ShouldBe(collapsed, ignoreOrder: true);
        var recovered = ToolbarLayout.Calculate(222, Groups, 30, collapsed, 12);
        recovered.ShouldBe(new[] { 1 }, ignoreOrder: true);
        ToolbarLayout.Calculate(210, Groups, 30, recovered, 12).ShouldBe(recovered, ignoreOrder: true);
        ToolbarLayout.Calculate(209, Groups, 30, recovered, 12).ShouldBe(collapsed, ignoreOrder: true);
    }

    /// <summary>Empty and unbounded strips never require overflow.</summary>
    [Fact]
    public void EmptyAndUnboundedLayoutsAreStable()
    {
        ToolbarLayout.Calculate(0, [], 30).ShouldBeEmpty();
        ToolbarLayout.Calculate(double.PositiveInfinity, Groups, 30).ShouldBeEmpty();
    }
}
