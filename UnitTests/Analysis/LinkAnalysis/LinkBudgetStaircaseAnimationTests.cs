using CAP.Avalonia.Controls.HelpAnimations;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// The Link help scene must tell the same story as the analysis: power only falls along a
/// passive link, and the detector input sits above the required level by a positive margin.
/// </summary>
public class LinkBudgetStaircaseAnimationTests
{
    [Fact]
    public void StageLevels_OnlyFallAlongTheLink()
    {
        var levels = LinkBudgetStaircaseAnimation.StageLevelsDbm;
        for (int i = 1; i < levels.Length; i++)
            levels[i].ShouldBeLessThanOrEqualTo(levels[i - 1]);
    }

    [Fact]
    public void Margin_IsPositiveAndMatchesTheShippedExampleScale()
    {
        LinkBudgetStaircaseAnimation.MarginDb.ShouldBe(5.3, 1e-9);
        LinkBudgetStaircaseAnimation.ShowcasePhases.ShouldAllBe(p => p > 0 && p < 1);
    }
}
