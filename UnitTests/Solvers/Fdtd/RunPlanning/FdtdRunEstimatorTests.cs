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
    public void Estimate_3DReferenceBend_CountsTheUpperHalfOfTheSymmetricCell()
    {
        var estimate = FdtdRunEstimator.Estimate(ReferenceBend3D(), ranks: 4);

        // 8.25 µm × 40 px/µm = 330 cells laterally, 4.22 µm × 40 = 169 cells vertically,
        // of which the z-mirror steps the upper 85.
        estimate.Voxels.ShouldBe(330L * 330 * 85);
        estimate.Dimensionality.ShouldBe(FdtdDimensionality.ThreeD);
        estimate.Resolution.ShouldBe(40);
    }

    [Fact]
    public void Estimate_ZMirror_HalvesRunTimeAndFieldMemory()
    {
        var symmetric = ReferenceBend3D();
        symmetric.UsesZMirror.ShouldBeTrue();
        var mirrored = FdtdRunEstimator.Estimate(symmetric, 4);

        var full = 330L * 330 * 169;
        (mirrored.Voxels / (double)full).ShouldBe(0.5, 0.01);
        (symmetric with { Dimensionality = FdtdDimensionality.TwoD }).UsesZMirror.ShouldBeFalse();
    }

    [Fact]
    public void Estimate_3DReferenceBend_AgreesWithTheBenchmarkWithinAFactorOfTwo()
    {
        // The benchmark simulated half the cell (z mirror), as the app now does: 2252 s and
        // 1.85 GB peak RSS on 4 ranks.
        const double benchmarkSeconds = 2252;
        const double benchmarkBytes = 1.85 * BytesPerGigabyte;

        var estimate = FdtdRunEstimator.Estimate(ReferenceBend3D(), ranks: 4);

        estimate.Duration.TotalSeconds.ShouldBeInRange(benchmarkSeconds / 2, benchmarkSeconds * 2);
        ((double)estimate.MemoryBytes).ShouldBeInRange(benchmarkBytes * 0.8, benchmarkBytes * 1.25);
    }

    [Fact]
    public void Estimate_2DAtItsDefaultIsAtLeastFiftyTimesCheaperThan3DAtItsDefault()
    {
        var threeD = FdtdRunEstimator.Estimate(ReferenceBend3D(FdtdResolutionPolicy.ThreeD), ranks: 8);
        var twoD = FdtdRunEstimator.Estimate(ReferenceBend3D(FdtdResolutionPolicy.TwoD)
            with { Dimensionality = FdtdDimensionality.TwoD }, ranks: 8);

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
    public void Estimate_ChargesAFieldVolumeOnlyWhenOneIsRecorded()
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
        footprint.CapturesFieldVolume.ShouldBeTrue("a 3D field capture records the volume");
    }

    [Fact]
    public void Estimate_A3DFieldCapture_ChargesTheVolumeAndItsPerRankReadout()
    {
        var request = new FdtdSMatrixRequest
        {
            Polygons = new[] { new FdtdPolygon { Points = new[] { new FdtdPoint(0, 0), new FdtdPoint(2.25, 2.25) } } },
            Ports = new[] { new FdtdPort { Name = "o1", X = 0, Y = 0 } },
        }.WithDimensionality(FdtdDimensionality.ThreeD);
        var withField = FdtdRunEstimator.Estimate(FdtdRunFootprint.FromRequest(request with { CaptureField = true }), 4);
        var withoutField = FdtdRunEstimator.Estimate(FdtdRunFootprint.FromRequest(request), 4);

        var voxels = (double)withoutField.Voxels;
        var extra = withField.MemoryBytes - withoutField.MemoryBytes;
        // DFT on the stepped half, plus one gathered component of the whole (mirrored) volume
        // per rank and the master's reduction copies.
        var expected = voxels * FdtdRunEstimator.FieldVolumeBytesPerVoxel
                       + 2 * voxels * (FdtdRunEstimator.GatheredComponentBytesPerVoxel * 4
                                       + FdtdRunEstimator.VolumeReductionBytesPerVoxel);
        ((double)extra).ShouldBe(expected, expected * 1e-6);
        withField.Duration.ShouldBe(withoutField.Duration);
    }

    [Fact]
    public void Estimate_VolumeReadout_GrowsWithTheRankCount()
    {
        var footprint = ReferenceBend3D() with { CapturesFieldVolume = true };
        var plain = ReferenceBend3D();

        var extraOn4 = FdtdRunEstimator.Estimate(footprint, 4).MemoryBytes - FdtdRunEstimator.Estimate(plain, 4).MemoryBytes;
        var extraOn8 = FdtdRunEstimator.Estimate(footprint, 8).MemoryBytes - FdtdRunEstimator.Estimate(plain, 8).MemoryBytes;

        extraOn8.ShouldBeGreaterThan(extraOn4, "every rank receives the gathered component");
    }

    [Fact]
    public void Estimate_2DFieldCapture_ChargesNoVolume()
    {
        var request = new FdtdSMatrixRequest
        {
            Polygons = new[] { new FdtdPolygon { Points = new[] { new FdtdPoint(0, 0), new FdtdPoint(2.25, 2.25) } } },
            CaptureField = true,
        };

        FdtdRunFootprint.FromRequest(request).CapturesFieldVolume.ShouldBeFalse();
    }

    [Theory]
    [InlineData(FdtdDimensionality.TwoD, 20)]
    [InlineData(FdtdDimensionality.ThreeD, 32)]
    public void WithDimensionality_UsesTheModesDefaultResolution(FdtdDimensionality mode, int resolution)
    {
        new FdtdSMatrixRequest().WithDimensionality(mode).Resolution.ShouldBe(resolution);
        FdtdResolutionPolicy.For(mode).ShouldBe(resolution);
    }
}
