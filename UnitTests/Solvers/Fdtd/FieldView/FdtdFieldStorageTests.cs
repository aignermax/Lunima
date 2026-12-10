using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Binary field format, the 2 MB storage budget and the per-user field store.</summary>
public class FdtdFieldStorageTests
{
    [Fact]
    public void Codec_RoundTrip_KeepsGridExtentMetadataAndValuesToFloat16Precision()
    {
        var field = SyntheticFieldFactory.Bend();

        var decoded = FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(field));

        decoded.Width.ShouldBe(field.Width);
        decoded.Height.ShouldBe(field.Height);
        decoded.MinX.ShouldBe(field.MinX);
        decoded.MaxY.ShouldBe(field.MaxY);
        decoded.ExcitedPort.ShouldBe("o1");
        decoded.SnapshotComponent.ShouldBe("Ez");
        decoded.Wavelengths.ShouldBe(field.Wavelengths);
        decoded.FrameTimes.ShouldBe(field.FrameTimes);
        decoded.Outline.Single().Points.Count.ShouldBe(field.Outline.Single().Points.Count);
        decoded.Outline.Single().Points[3].ShouldBe(field.Outline.Single().Points[3]);
        decoded.PortPower.ShouldBe(field.PortPower);
        for (int i = 0; i < field.PixelCount; i += 37)
        {
            decoded.Intensity[1][i].ShouldBe(field.Intensity[1][i], 1e-3);
            decoded.Frames[5][i].ShouldBe(field.Frames[5][i], 1e-3);
        }
    }

    [Fact]
    public void Codec_RoundTrip_KeepsTheStampedSMatrixTransmission()
    {
        var field = SyntheticFieldFactory.Bend();
        field = field with { PortPower = field.PortPower! with { SMatrixTransmission = 0.8047 } };

        var decoded = FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(field));

        decoded.PortPower!.SMatrixTransmission.ShouldBe(0.8047);
    }

    [Fact]
    public void Codec_RejectsForeignAndTruncatedBytes()
    {
        Should.Throw<InvalidDataException>(() => FdtdFieldCodec.Decode("NOPE12345"u8.ToArray()));
        var bytes = FdtdFieldCodec.Encode(SyntheticFieldFactory.Bend());
        Should.Throw<InvalidDataException>(() => FdtdFieldCodec.Decode(bytes[..(bytes.Length / 2)]));
    }

    [Fact]
    public void Encode_RejectsMapsThatDoNotMatchTheGrid()
    {
        var field = SyntheticFieldFactory.Bend() with { Width = 10 };

        Should.Throw<InvalidDataException>(() => FdtdFieldCodec.Encode(field));
    }

    [Fact]
    public void Budget_ReducesAnOversizedFieldUnderTwoMegabytes_KeepingEveryWavelength()
    {
        var big = WithNoise(SyntheticFieldFactory.Bend(size: 320, wavelengths: 11, frames: 48));
        FdtdFieldCodec.Encode(big).Length.ShouldBeGreaterThan(FdtdFieldBudget.MaxEncodedBytes);

        var (fitted, bytes) = FdtdFieldBudget.Fit(big);

        bytes.Length.ShouldBeLessThanOrEqualTo(FdtdFieldBudget.MaxEncodedBytes);
        fitted.Wavelengths.Count.ShouldBe(11);
        fitted.Intensity.Count.ShouldBe(11);
        fitted.MinX.ShouldBe(big.MinX);
        fitted.MaxY.ShouldBe(big.MaxY);
        FdtdFieldCodec.Decode(bytes).Width.ShouldBe(fitted.Width);
    }

    [Fact]
    public void Budget_LeavesASmallFieldUntouched()
    {
        var field = SyntheticFieldFactory.Bend();

        var (fitted, _) = FdtdFieldBudget.Fit(field);

        fitted.ShouldBeSameAs(field);
    }

    [Fact]
    public void Downsample_AveragesBlocksAndKeepsTheExtent()
    {
        var field = SyntheticFieldFactory.Bend(size: 5, wavelengths: 1, frames: 0);
        var reduced = FdtdFieldResampler.Downsample(field, 2);

        reduced.Width.ShouldBe(3);
        reduced.Height.ShouldBe(3);
        var expected = (field.Intensity[0][0] + field.Intensity[0][1] + field.Intensity[0][5] + field.Intensity[0][6]) / 4;
        reduced.Intensity[0][0].ShouldBe(expected, 1e-6);
        reduced.Intensity[0][8].ShouldBe(field.Intensity[0][24], 1e-6);
        reduced.MaxX.ShouldBe(field.MaxX);
    }

    [Fact]
    public void ThinFrames_KeepsEveryOtherFrameAndItsTime()
    {
        var field = SyntheticFieldFactory.Bend(frames: 5);

        var thinned = FdtdFieldResampler.ThinFrames(field);

        thinned.Frames.Count.ShouldBe(3);
        thinned.FrameTimes.ShouldBe(new[] { field.FrameTimes[0], field.FrameTimes[2], field.FrameTimes[4] });
    }

    [Fact]
    public void Store_SavesWithinBudgetAndLoadsTheSameField()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lunima-field-store-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FdtdFieldStore(dir);

            var (_, bytes) = store.Save("component-a", SyntheticFieldFactory.Bend());
            var loaded = store.TryLoad("component-a", out var error);

            error.ShouldBeNull();
            bytes.ShouldBeLessThanOrEqualTo(FdtdFieldBudget.MaxEncodedBytes);
            new FileInfo(store.PathFor("component-a")).Length.ShouldBe(bytes);
            loaded!.Width.ShouldBe(64);
            store.TryLoad("component-b", out _).ShouldBeNull();
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Store_ReportsACorruptFileInsteadOfThrowing()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lunima-field-store-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FdtdFieldStore(dir);
            Directory.CreateDirectory(dir);
            File.WriteAllText(store.PathFor("broken"), "not a field");

            store.TryLoad("broken", out var error).ShouldBeNull();

            error.ShouldNotBeNull();
            error.ShouldContain("could not be read");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Incompressible content, so the budget really has to cut.</summary>
    private static FdtdFieldData WithNoise(FdtdFieldData field)
    {
        var random = new Random(1682);
        float[] Noisy(float[] map) => map.Select(v => v + (float)random.NextDouble() * 0.5f).ToArray();
        return field with
        {
            Intensity = field.Intensity.Select(Noisy).ToList(),
            Frames = field.Frames.Select(Noisy).ToList(),
        };
    }
}
