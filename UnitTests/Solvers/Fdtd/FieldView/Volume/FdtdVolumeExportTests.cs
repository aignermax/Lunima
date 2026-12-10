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
        }, ignoreOrder: true);

        var (header, data) = ReadNpy(zip.GetEntry("Ey.npy")!);
        header.ShouldContain("'descr': '<f4'");
        header.ShouldContain("'shape': (4, 5, 6)");
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(volume.Index(3, 2, 1) * 4))
            .ShouldBe(volume.Components["Ey"][volume.Index(3, 2, 1)]);

        var (_, z) = ReadNpy(zip.GetEntry("z_um.npy")!);
        BinaryPrimitives.ReadDoubleLittleEndian(z.AsSpan(0)).ShouldBe(volume.Coordinate(FdtdVolumeAxis.Z, 0), 1e-12);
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

    private static (string Header, byte[] Data) ReadNpy(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        var bytes = m.ToArray();
        var headerLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8));
        return (Encoding.ASCII.GetString(bytes, 10, headerLength), bytes[(10 + headerLength)..]);
    }
}
