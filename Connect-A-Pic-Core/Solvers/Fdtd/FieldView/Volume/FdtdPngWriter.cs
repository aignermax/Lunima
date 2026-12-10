using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Minimal PNG encoder (8-bit RGBA, no filtering) for exporting a field slice. Pure .NET,
/// so an export runs on a worker thread and needs no imaging library.
/// </summary>
public static class FdtdPngWriter
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
    private const byte BitDepth = 8;
    private const byte ColorTypeRgba = 6;
    private const int BytesPerPixel = 4;
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Writes a BGRA8888 image (row 0 at the top) as PNG.</summary>
    public static void WriteBgra(Stream output, int width, int height, byte[] bgra)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(bgra);
        if (width <= 0 || height <= 0 || bgra.Length != width * height * BytesPerPixel)
            throw new ArgumentException($"Image of {bgra.Length} bytes does not match {width}×{height}.", nameof(bgra));

        output.Write(Signature);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = BitDepth;
        ihdr[9] = ColorTypeRgba;
        WriteChunk(output, "IHDR", ihdr);
        WriteChunk(output, "IDAT", Compress(width, height, bgra));
        WriteChunk(output, "IEND", Array.Empty<byte>());
    }

    private static byte[] Compress(int width, int height, byte[] bgra)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[1 + width * BytesPerPixel];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var source = (y * width + x) * BytesPerPixel;
                    var target = 1 + x * BytesPerPixel;
                    row[target] = bgra[source + 2];
                    row[target + 1] = bgra[source + 1];
                    row[target + 2] = bgra[source];
                    row[target + 3] = bgra[source + 3];
                }
                zlib.Write(row);
            }
        }
        return buffer.ToArray();
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(typeBytes, data));
        output.Write(number);
    }

    /// <summary>CRC-32 (ISO-HDLC) over the chunk type and data, as PNG requires.</summary>
    internal static uint Crc(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in type.Concat(data))
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }
}
