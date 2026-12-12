using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>Slices, display scale and slice outlines of a field volume.</summary>
public class FdtdVolumeSlicingTests
{
    private static readonly FdtdFieldVolume Volume = SyntheticFieldVolumeFactory.Bend();
    private static readonly IReadOnlyList<FdtdPolygon> Outline = SyntheticFieldFactory.Bend().Outline;

    [Theory]
    [InlineData(FdtdVolumeAxis.Z, 40, 40)]
    [InlineData(FdtdVolumeAxis.X, 40, 24)]
    [InlineData(FdtdVolumeAxis.Y, 40, 24)]
    public void Slice_HasThePlaneOfItsAxis(FdtdVolumeAxis axis, int width, int height)
    {
        var slice = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, axis, 5, false, Outline);

        (slice.Width, slice.Height).ShouldBe((width, height));
        slice.Values.Length.ShouldBe(width * height);
    }

    [Fact]
    public void CoreSlice_IsBrightAndAFarSliceIsDark()
    {
        var core = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.Z, 12, false, Outline);
        var top = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.Z, 23, false, Outline);

        core.Values.Max().ShouldBeGreaterThan(0.9f);
        top.Values.Max().ShouldBeLessThan(1e-6f);
        core.Position.ShouldBe(Volume.Coordinate(FdtdVolumeAxis.Z, 12), 1e-12);
    }

    [Fact]
    public void Slice_ClampsAnOutOfRangeIndex()
    {
        var slice = FdtdVolumeSlicer.Slice(Volume, "Ey", FdtdVolumeAxis.X, 999, false, Outline);

        slice.Position.ShouldBe(Volume.Coordinate(FdtdVolumeAxis.X, Volume.Nx - 1), 1e-12);
    }

    [Theory]
    [InlineData(1f, false, 1f)]
    [InlineData(0.1f, false, 0.75f)]
    [InlineData(0.0001f, false, 0f)]
    [InlineData(0.1f, true, 0.5f)]
    [InlineData(-0.1f, true, -0.5f)]
    [InlineData(0f, false, 0f)]
    public void LogScale_MapsDecibelsAboveTheFloor(float value, bool signed, float expected)
    {
        FdtdVolumeSlicer.Display(value, signed, logScale: true).ShouldBe(expected, 1e-5f);
    }

    [Fact]
    public void LinearScale_KeepsTheValue()
    {
        FdtdVolumeSlicer.Display(-0.3f, signed: true, logScale: false).ShouldBe(-0.3f);
    }

    [Fact]
    public void CoreSlice_ShowsTheWaveguideOutline_AndACladdingSliceShowsNone()
    {
        var core = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.Z, 12, false, Outline);
        var cladding = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.Z, 20, false, Outline);

        core.Outline.Count.ShouldBe(1);
        cladding.Outline.ShouldBeEmpty();
    }

    [Fact]
    public void CrossSection_ShowsTheCoreAsARectangleOfCoreHeight()
    {
        // x = 0.02 cuts the bend near its input, where the guide runs along x at y ≈ 0.
        var index = Enumerable.Range(0, Volume.Nx).First(i => Volume.Coordinate(FdtdVolumeAxis.X, i) > 0);
        var slice = FdtdVolumeSlicer.Slice(Volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.X, index, false, Outline);

        slice.Outline.ShouldNotBeEmpty();
        var rectangle = slice.Outline[0].Points;
        rectangle.Min(p => p.Y).ShouldBe(Volume.CoreMinZ, 1e-9);
        rectangle.Max(p => p.Y).ShouldBe(Volume.CoreMaxZ, 1e-9);
        (rectangle.Max(p => p.X) - rectangle.Min(p => p.X)).ShouldBe(SyntheticFieldFactory.WaveguideWidth, 0.05);
    }

    [Fact]
    public void Validate_RejectsAComponentOfTheWrongSize()
    {
        var broken = Volume with { Components = new Dictionary<string, float[]> { ["Ey"] = new float[3] } };

        Should.Throw<InvalidDataException>(broken.Validate);
    }
}
