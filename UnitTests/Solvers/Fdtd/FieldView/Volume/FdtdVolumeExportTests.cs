using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>NumPy .npz and PNG writers of the 3D field view exports.</summary>
public class FdtdVolumeExportTests
{
    [Fact]
    public void Npz_HoldsEveryComponentAndTheCoordinates()
    {
        var volume = SyntheticFieldVolumeFactory.Bend(6, 5, 4);
        using var stream = new MemoryStream();
        FdtdFieldNpzWriter.Write(stream, volume);

        using var zip = new ZipArchive(new MemoryStream(stream.ToArray()), ZipArchiveMode.Read);
        zip.Entries.Select(e => e.Name).ShouldBe(new[]
        {
            "E_intensity.npy", "H_intensity.npy", "Ex.npy", "Ey.npy", "Ez.npy", "Hx.npy", "Hy.npy", "Hz.npy",
            "x_um.npy", "y_um.npy", "z_um.npy", "wavelength_um.npy", "core_z_um.npy",
            "axes.npy", "spacing_um.npy", "origin_um.npy", "metadata.npy",
        }, ignoreOrder: true);

        var (header, data) = ReadNpy(zip.GetEntry("Ey.npy")!);
        header.ShouldContain("'descr': '<f4'");
        header.ShouldContain("'shape': (4, 5, 6)");
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(volume.Index(3, 2, 1) * 4))
            .ShouldBe(volume.Components["Ey"][volume.Index(3, 2, 1)]);

        var (_, z) = ReadNpy(zip.GetEntry("z_um.npy")!);
        BinaryPrimitives.ReadDoubleLittleEndian(z.AsSpan(0)).ShouldBe(volume.Coordinate(FdtdVolumeAxis.Z, 0), 1e-12);
    }

    [Fact]
    public void Npz_SaysItsAxisOrderSpacingAndWhatTheValuesAre()
    {
        var volume = SyntheticFieldVolumeFactory.Bend(6, 5, 4);
        using var stream = new MemoryStream();
        FdtdFieldNpzWriter.Write(stream, volume);
        using var zip = new ZipArchive(new MemoryStream(stream.ToArray()), ZipArchiveMode.Read);

        var (axesHeader, axes) = ReadNpy(zip.GetEntry("axes.npy")!);
        axesHeader.ShouldContain("'descr': '<U1'");
        Encoding.UTF32.GetString(axes).ShouldBe("zyx");
        var (_, spacing) = ReadNpy(zip.GetEntry("spacing_um.npy")!);
        BinaryPrimitives.ReadDoubleLittleEndian(spacing.AsSpan(16))
            .ShouldBe((volume.MaxX - volume.MinX) / volume.Nx, 1e-12, "x is last");
        var (_, origin) = ReadNpy(zip.GetEntry("origin_um.npy")!);
        BinaryPrimitives.ReadDoubleLittleEndian(origin.AsSpan(0)).ShouldBe(volume.Coordinate(FdtdVolumeAxis.Z, 0), 1e-12);

        var (_, metadata) = ReadNpy(zip.GetEntry("metadata.npy")!);
        using var json = System.Text.Json.JsonDocument.Parse(Encoding.UTF32.GetString(metadata));
        json.RootElement.GetProperty("units").GetProperty("coordinates").GetString().ShouldBe("um");
        json.RootElement.GetProperty("values").GetString().ShouldContain("real part");
        json.RootElement.GetProperty("quantization").GetString().ShouldContain("float16");
    }

    /// <summary>
    /// scripts/tests/fixtures/fdtd_volume_sample.npz is what the Python round-trip test loads with
    /// numpy; it must hold exactly what the writer produces today.
    /// Regenerate: set LUNIMA_WRITE_NPZ_FIXTURE=1 and run this test.
    /// </summary>
    [Fact]
    public void Npz_PythonFixture_MatchesTheWriter()
    {
        var path = Path.Combine(Regression.GoldenManifest.LocateRepositoryRoot(),
            "scripts", "tests", "fixtures", "fdtd_volume_sample.npz");
        using var fresh = new MemoryStream();
        FdtdFieldNpzWriter.Write(fresh, FixtureVolume());
        if (Environment.GetEnvironmentVariable("LUNIMA_WRITE_NPZ_FIXTURE") == "1")
            File.WriteAllBytes(path, fresh.ToArray());

        using var expected = new ZipArchive(new MemoryStream(fresh.ToArray()), ZipArchiveMode.Read);
        using var actual = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
        actual.Entries.Select(e => e.Name).ShouldBe(expected.Entries.Select(e => e.Name), ignoreOrder: true);
        foreach (var entry in expected.Entries)
            Content(actual.GetEntry(entry.Name)!).ShouldBe(Content(entry), entry.Name);
    }

    [Theory]
    [InlineData("<f4", "(4, 5, 6)")]
    [InlineData("<f8", "()")]
    public void NpyHeader_IsVersion1AndAligned(string descr, string shape)
    {
        var header = FdtdFieldNpzWriter.NpyHeader(descr, shape);

        header[0].ShouldBe((byte)0x93);
        Encoding.ASCII.GetString(header, 1, 5).ShouldBe("NUMPY");
        (header.Length % 64).ShouldBe(0);
        header[^1].ShouldBe((byte)'\n');
        BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(8)).ShouldBe((ushort)(header.Length - 10));
    }

    [Fact]
    public void Png_IsAValidRgbaImageOfTheGivenPixels()
    {
        var bgra = new byte[] { 10, 20, 30, 255, 40, 50, 60, 255, 70, 80, 90, 255, 1, 2, 3, 255 };
        using var stream = new MemoryStream();
        FdtdPngWriter.WriteBgra(stream, 2, 2, bgra);
        var png = stream.ToArray();

        png.Take(8).ShouldBe(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)).ShouldBe(2);
        png[^4..].ShouldBe(new byte[] { 0xAE, 0x42, 0x60, 0x82 }, "IEND carries its fixed CRC");

        var idatLength = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        using var zlib = new ZLibStream(new MemoryStream(png, 41, idatLength), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        raw.ToArray().ShouldBe(new byte[] { 0, 30, 20, 10, 255, 60, 50, 40, 255, 0, 90, 80, 70, 255, 3, 2, 1, 255 });
    }

    [Fact]
    public void Png_RejectsAMismatchedBuffer()
    {
        Should.Throw<ArgumentException>(() => FdtdPngWriter.WriteBgra(new MemoryStream(), 2, 2, new byte[3]));
    }

    /// <summary>
    /// 4 × 3 × 2 voxels of 0.1 µm (x), 0.2 µm (y), 0.5 µm (z) from (0, -0.3, -0.5); Ey holds
    /// (i + 10 j + 100 k) / 1000 and |E|² is 1 only at (3, 2, 1). Plain arithmetic, so the file
    /// is the same on every platform.
    /// </summary>
    private static FdtdFieldVolume FixtureVolume()
    {
        const int nx = 4, ny = 3, nz = 2;
        var ey = new float[nx * ny * nz];
        var e2 = new float[nx * ny * nz];
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                    ey[(k * ny + j) * nx + i] = (i + 10 * j + 100 * k) / 1000f;
        e2[^1] = 1f;
        return new FdtdFieldVolume
        {
            Nx = nx, Ny = ny, Nz = nz,
            MinX = 0, MaxX = 0.4, MinY = -0.3, MaxY = 0.3, MinZ = -0.5, MaxZ = 0.5,
            CoreMinZ = -0.11, CoreMaxZ = 0.11, WavelengthUm = 1.55,
            Components = new Dictionary<string, float[]> { [FdtdFieldVolume.ElectricIntensity] = e2, ["Ey"] = ey },
        };
    }

    private static byte[] Content(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    private static (string Header, byte[] Data) ReadNpy(ZipArchiveEntry entry)
    {
        var bytes = Content(entry);
        var headerLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8));
        return (Encoding.ASCII.GetString(bytes, 10, headerLength), bytes[(10 + headerLength)..]);
    }
}
