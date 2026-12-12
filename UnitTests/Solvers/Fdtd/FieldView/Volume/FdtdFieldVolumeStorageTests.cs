using System.Text;
using System.Text.Json;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>Storing (codec, size budget) and reading (bridge JSON) a field that carries a volume.</summary>
public class FdtdFieldVolumeStorageTests
{
    [Fact]
    public void Codec_RoundTripsTheVolume()
    {
        var field = SyntheticFieldVolumeFactory.FieldWithVolume();

        var decoded = FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(field));

        var volume = decoded.Volume.ShouldNotBeNull();
        (volume.Nx, volume.Ny, volume.Nz).ShouldBe((40, 40, 24));
        volume.CoreMaxZ.ShouldBe(SyntheticFieldVolumeFactory.CoreHalfHeight);
        volume.AvailableComponents.ShouldBe(field.Volume!.AvailableComponents);
        var index = volume.Index(20, 3, 12);
        volume.Components["Ey"][index].ShouldBe(field.Volume.Components["Ey"][index], 2e-3f);
    }

    [Fact]
    public void Codec_ReadsA2DFieldWithoutVolume()
    {
        FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(SyntheticFieldFactory.Bend())).Volume.ShouldBeNull();
    }

    [Fact]
    public void Budget_ThinsTheAnimationBeforeTheVolume()
    {
        var field = SyntheticFieldVolumeFactory.FieldWithVolume() with { Volume = SyntheticFieldVolumeFactory.Bend(64, 64, 32) };
        field.Frames.Count.ShouldBeGreaterThan(FdtdFieldBudget.MinFrames);
        var full = FdtdFieldCodec.Encode(field).Length;

        var (fitted, _) = FdtdFieldBudget.Fit(field, full - 1);

        fitted.Frames.Count.ShouldBeLessThan(field.Frames.Count);
        (fitted.Volume!.Nx, fitted.Volume.Ny, fitted.Volume.Nz).ShouldBe((64, 64, 32), "frames go first");
    }

    [Fact]
    public void Budget_HalvesTheVolumeOnlyDownToItsMinimumSide()
    {
        var field = SyntheticFieldVolumeFactory.FieldWithVolume() with { Volume = SyntheticFieldVolumeFactory.Bend(64, 64, 32) };
        var thinned = field with { Frames = field.Frames.Take(FdtdFieldBudget.MinFrames).ToList(),
                                   FrameTimes = field.FrameTimes.Take(FdtdFieldBudget.MinFrames).ToList() };
        var full = FdtdFieldCodec.Encode(thinned).Length;

        var (fitted, bytes) = FdtdFieldBudget.Fit(thinned, full - 1);

        bytes.Length.ShouldBeLessThan(full);
        (fitted.Volume!.Nx, fitted.Volume.Ny, fitted.Volume.Nz).ShouldBe((32, 32, 32), "z stays: 16 would be below the minimum side");
        (fitted.Width, fitted.Frames.Count).ShouldBe((thinned.Width, thinned.Frames.Count));
        fitted.Volume.Components[FdtdFieldVolume.ElectricIntensity].Max().ShouldBe(1f, 1e-6f, "renormalised after averaging");
    }

    [Fact]
    public void Halve_StopsAtTheMinimumSide()
    {
        var volume = SyntheticFieldVolumeFactory.Bend(48, 49, 24);

        FdtdFieldVolumeResampler.CanHalve(volume).ShouldBeTrue();
        var halved = FdtdFieldVolumeResampler.Halve(volume);
        (halved.Nx, halved.Ny, halved.Nz).ShouldBe((24, 25, 24), "y: 49 halves to 25 blocks, the last one partial");
        FdtdFieldVolumeResampler.CanHalve(halved).ShouldBeFalse();
    }

    [Fact]
    public void Halve_AnOddAxis_KeepsTheVoxelCentresOnTheAveragedSamples()
    {
        var volume = SyntheticFieldVolumeFactory.Bend(48, 49, 24);
        var pitch = (volume.MaxY - volume.MinY) / volume.Ny;

        var halved = FdtdFieldVolumeResampler.Halve(volume);

        halved.MaxY.ShouldBe(volume.MinY + 50 * pitch, 1e-9, "the partial last block spans a whole block");
        halved.Coordinate(FdtdVolumeAxis.Y, 0).ShouldBe(volume.MinY + pitch, 1e-9, "centre of samples 0 and 1");
        halved.MaxX.ShouldBe(volume.MaxX, 1e-9);
    }

    [Fact]
    public void Json_ReadsTheVolumeOfA3DRun()
    {
        var json = BridgeJson(Volume(nx: 2, ny: 2, nz: 2, arrays: 2));

        var field = Read(json, out var error);

        error.ShouldBeNull();
        var volume = field.ShouldNotBeNull().Volume.ShouldNotBeNull();
        volume.AvailableComponents.ShouldBe(new[] { FdtdFieldVolume.ElectricIntensity, "Ey" });
        volume.Components["Ey"][7].ShouldBe(0.5f);
    }

    [Fact]
    public void Json_DropsAMalformedVolumeButKeepsTheMaps()
    {
        var field = Read(BridgeJson(Volume(nx: 3, ny: 2, nz: 2, arrays: 2)), out var error);

        field.ShouldNotBeNull().Volume.ShouldBeNull();
        error.ShouldNotBeNull().ShouldContain("volume");
    }

    private static FdtdFieldData? Read(string json, out string? error)
    {
        using var doc = JsonDocument.Parse(json);
        return FdtdFieldJsonContract.TryRead(doc.RootElement, Array.Empty<CAP_Core.Solvers.Fdtd.FdtdPolygon>(), "Meep 3D", out error);
    }

    private static string Volume(int nx, int ny, int nz, int arrays)
    {
        var halfs = Convert.ToBase64String(Enumerable.Repeat((byte[])BitConverter.GetBytes((Half)0.5f), 8).SelectMany(b => b).ToArray());
        var data = string.Join(",", Enumerable.Repeat($"\"{halfs}\"", arrays));
        return $"{{\"nx\":{nx},\"ny\":{ny},\"nz\":{nz},\"x_min\":0,\"x_max\":1,\"y_min\":0,\"y_max\":1,\"z_min\":-1,\"z_max\":1," +
               $"\"core_z_min\":-0.11,\"core_z_max\":0.11,\"wavelength\":1.55,\"components\":[\"|E|²\",\"Ey\"],\"data_f16\":[{data}]}}";
    }

    private static string BridgeJson(string volume)
    {
        var map = Convert.ToBase64String(Enumerable.Repeat((byte[])BitConverter.GetBytes((Half)1f), 4).SelectMany(b => b).ToArray());
        var sb = new StringBuilder();
        sb.Append("{\"is_3d\":true,\"field\":{\"width\":2,\"height\":2,\"x_min\":0,\"y_min\":0,\"x_max\":1,\"y_max\":1,");
        sb.Append("\"excited_port\":\"o1\",\"snapshot_component\":\"Hz\",\"wavelengths\":[1.55],");
        sb.Append($"\"intensity_f16\":[\"{map}\"],\"frames_f16\":[],\"frame_times\":[],\"volume\":{volume}}}}}");
        return sb.ToString();
    }
}
