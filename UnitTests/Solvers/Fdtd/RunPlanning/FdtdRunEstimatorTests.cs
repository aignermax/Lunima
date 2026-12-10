using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.RunPlanning;

/// <summary>Run-time and memory estimate of an FDTD run before it starts (#1719).</summary>
public class FdtdRunEstimatorTests
{
    private const double BytesPerGigabyte = 1024.0 * 1024 * 1024;

    // R = 2 µm, 500 nm bend: about 2.25 µm footprint; with 2 µm padding and 1 µm PML the
    // cell is 8.25 µm square, the cell of the benchmark's R = 2 µm probe.
    private static FdtdRunFootprint ReferenceBend3D(int resolution = 40) => new()
    {
        WidthUm = 2.25,
        HeightUm = 2.25,
        PortCount = 1,
        Resolution = resolution,
        Dimensionality = FdtdDimensionality.ThreeD,
    };

    [Fact]
    public void Estimate_3DReferenceBend_CountsTheFullCell()
    {
        var estimate = FdtdRunEstimator.Estimate(ReferenceBend3D(), ranks: 4);

        // 8.25 µm × 40 px/µm = 330 cells laterally, 4.22 µm × 40 = 169 cells vertically.
        estimate.Voxels.ShouldBe(330L * 330 * 169);
        estimate.Dimensionality.ShouldBe(FdtdDimensionality.ThreeD);
    }

    [Fact]
    public void Estimate_3DReferenceBend_AgreesWithTheBenchmarkWithinAFactorOfTwo()
    {
        // The benchmark simulated half the cell (z mirror): 2252 s and 1.85 GB on 4 ranks.
        // The app's pipeline simulates the whole cell, so it needs about twice that.
        const double benchmarkSecondsFullCell = 2 * 2252;
        const double benchmarkBytesFullCell = (2 * (1.85 - 0.43) + 0.43) * BytesPerGigabyte;

        var estimate = FdtdRunEstimator.Estimate(ReferenceBend3D(), ranks: 4);

        estimate.Duration.TotalSeconds.ShouldBeInRange(benchmarkSecondsFullCell / 2, benchmarkSecondsFullCell * 2);
        ((double)estimate.MemoryBytes).ShouldBeInRange(benchmarkBytesFullCell * 0.8, benchmarkBytesFullCell * 1.25);
    }

    [Fact]
    public void Estimate_2DIsAtLeastFiftyTimesCheaperThan3D()
    {
        var threeD = FdtdRunEstimator.Estimate(ReferenceBend3D(20), ranks: 8);
        var twoD = FdtdRunEstimator.Estimate(ReferenceBend3D(20) with { Dimensionality = FdtdDimensionality.TwoD }, ranks: 8);

        (threeD.Duration / twoD.Duration).ShouldBeGreaterThan(50);
        twoD.MemoryBytes.ShouldBeLessThan(threeD.MemoryBytes);
    }

    [Fact]
    public void Estimate_OneSimulationPerPort_ScalesTheDurationLinearly()
    {
        var one = FdtdRunEstimator.Estimate(ReferenceBend3D() with { PortCount = 1 }, 4);
        var four = FdtdRunEstimator.Estimate(ReferenceBend3D() with { PortCount = 4 }, 4);

        four.Simulations.ShouldBe(4);
        (four.Duration / one.Duration).ShouldBe(4, tolerance: 1e-9);
        four.MemoryBytes.ShouldBe(one.MemoryBytes);
    }

    [Fact]
    public void Estimate_FieldVolumeCapture_CostsExtraMemoryOnly()
    {
        var plain = FdtdRunEstimator.Estimate(ReferenceBend3D(), 4);
        var withVolume = FdtdRunEstimator.Estimate(ReferenceBend3D() with { CapturesFieldVolume = true }, 4);

        withVolume.MemoryBytes.ShouldBeGreaterThan(plain.MemoryBytes);
        withVolume.Duration.ShouldBe(plain.Duration);
    }

    [Theory]
    [InlineData(1, 0.25)]
    [InlineData(4, 1.0)]
    [InlineData(16, 2.0)]
    public void Throughput_IsLinearUpToFourRanksThenSublinear(int ranks, double relative)
    {
        FdtdRunEstimator.Throughput(ranks)
            .ShouldBe(FdtdRunEstimator.VoxelStepsPerSecondAtReferenceRanks * relative, tolerance: 1);
    }

    [Fact]
    public void Estimate_HigherResolution_CostsMore()
    {
        var coarse = FdtdRunEstimator.Estimate(ReferenceBend3D(24), 4);
        var fine = FdtdRunEstimator.Estimate(ReferenceBend3D(40), 4);

        fine.Duration.ShouldBeGreaterThan(coarse.Duration);
        fine.MemoryBytes.ShouldBeGreaterThan(coarse.MemoryBytes);
    }

    [Fact]
    public void FromRequest_UsesTheBoundingBoxOfPolygonsAndPorts()
    {
        var request = new FdtdSMatrixRequest
        {
            Polygons = new[]
            {
                new FdtdPolygon { Points = new[] { new FdtdPoint(0, -0.25), new FdtdPoint(10, -0.25), new FdtdPoint(10, 0.25) } },
            },
            Ports = new[] { new FdtdPort { Name = "o1", X = 0, Y = 0 }, new FdtdPort { Name = "o2", X = 10, Y = 3 } },
            Resolution = 30,
            Is3D = true,
            CaptureField = true,
        };

        var footprint = FdtdRunFootprint.FromRequest(request);

        footprint.WidthUm.ShouldBe(10);
        footprint.HeightUm.ShouldBe(3.25);
        footprint.PortCount.ShouldBe(2);
        footprint.Resolution.ShouldBe(30);
        footprint.Dimensionality.ShouldBe(FdtdDimensionality.ThreeD);
        footprint.CapturesFieldVolume.ShouldBeTrue();
    }
}
