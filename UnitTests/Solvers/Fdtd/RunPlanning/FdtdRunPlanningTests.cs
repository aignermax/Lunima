using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.RunPlanning;

/// <summary>Memory verdict, progress, timeout, rank count and the 2D/3D tag (#1719).</summary>
public class FdtdRunPlanningTests
{
    private const long Gigabyte = 1024L * 1024 * 1024;

    private static FdtdRunEstimate Estimate(long memoryBytes, double seconds = 600) =>
        new(FdtdDimensionality.ThreeD, 1000, 100, 1, 4, TimeSpan.FromSeconds(seconds), memoryBytes);

    [Theory]
    [InlineData(4, FdtdMemoryVerdict.Fits)]
    [InlineData(10, FdtdMemoryVerdict.Tight)]
    [InlineData(15, FdtdMemoryVerdict.Exceeds)]
    public void MemoryGuard_JudgesTheShareOfAvailableMemory(long gigabytes, FdtdMemoryVerdict expected)
    {
        FdtdMemoryGuard.Judge(Estimate(gigabytes * Gigabyte), 16 * Gigabyte).ShouldBe(expected);
    }

    [Fact]
    public void MemoryGuard_UnknownMemory_DoesNotBlock()
    {
        FdtdMemoryGuard.Judge(Estimate(100 * Gigabyte), 0).ShouldBe(FdtdMemoryVerdict.Fits);
    }

    [Fact]
    public void ProgressAfter_FollowsElapsedTimeAndNeverReachesOne()
    {
        var estimate = Estimate(Gigabyte, seconds: 100);

        estimate.ProgressAfter(TimeSpan.FromSeconds(25)).ShouldBe(0.25, tolerance: 1e-9);
        estimate.ProgressAfter(TimeSpan.FromSeconds(500)).ShouldBeLessThan(1);
        estimate.ProgressAfter(TimeSpan.Zero).ShouldBe(0);
    }

    [Fact]
    public void Timeout_IsFiveTimesTheEstimateButNotBelowTheFloor()
    {
        Estimate(Gigabyte, seconds: 3600).Timeout(TimeSpan.FromMinutes(30)).ShouldBe(TimeSpan.FromHours(5));
        Estimate(Gigabyte, seconds: 10).Timeout(TimeSpan.FromMinutes(30)).ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Theory]
    [InlineData(true, 0, 24, 8)]
    [InlineData(false, 0, 24, 16)]
    [InlineData(true, 0, 2, 2)]
    [InlineData(true, 3, 24, 3)]
    public void RankPlanner_CapsByDimensionalityAndHonoursARequest(bool is3D, int requested, int cpus, int expected)
    {
        FdtdRankPlanner.Resolve(is3D, requested, cpus).ShouldBe(expected);
    }

    [Theory]
    [InlineData("3D", null, "3D")]
    [InlineData(null, "FDTD Meep 2D", "2D")]
    [InlineData(null, "FDTD Tidy3D Cloud 3D", "3D")]
    [InlineData("2d", "FDTD Meep 3D", "2D")]
    [InlineData(null, "Lumerical import", null)]
    [InlineData(null, null, null)]
    public void DimensionalityTag_PrefersTheTagAndFallsBackToTheNote(string? tag, string? note, string? expected)
    {
        FdtdDimensionalityTag.Resolve(tag, note).ShouldBe(expected);
    }

    [Fact]
    public void WithDimensionality_CopiesTheRequestWithTheModesResolution()
    {
        var request = new FdtdSMatrixRequest { Resolution = 33, CaptureField = true };

        var threeD = request.WithDimensionality(FdtdDimensionality.ThreeD);

        threeD.Is3D.ShouldBeTrue();
        request.Is3D.ShouldBeFalse();
        threeD.Resolution.ShouldBe(FdtdResolutionPolicy.ThreeD);
        threeD.CaptureField.ShouldBeTrue();
        threeD.Stack3D.ShouldBe(Fdtd3DStack.Default);
    }

    [Fact]
    public void Default3DStack_IsTheBenchmarkRecipe()
    {
        var stack = Fdtd3DStack.Default;

        stack.CoreHeightUm.ShouldBe(0.22);
        stack.CoreIndex.ShouldBe(3.476);
        stack.CladdingIndex.ShouldBe(1.444);
        stack.CellHeightUm.ShouldBe(4.22, tolerance: 1e-12);
    }
}
