using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Compact binary form of an <see cref="FdtdFieldData"/>: a 5-byte preamble (magic
/// "LFLD" + format version) followed by a Deflate stream holding a JSON header and
/// every map as little-endian float16. float16 keeps ~3 significant digits, plenty
/// for a heat map, at a quarter of the size of double.
/// </summary>
public static class FdtdFieldCodec
{
    /// <summary>File extension used for stored fields.</summary>
    public const string FileExtension = ".lfield";

    private static readonly byte[] Magic = "LFLD"u8.ToArray();
    private const byte FormatVersion = 1;
    private const int MaxHeaderBytes = 4 * 1024 * 1024;

    /// <summary>Encodes a validated field into its compressed binary form.</summary>
    public static byte[] Encode(FdtdFieldData field)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.Validate();

        using var output = new MemoryStream();
        output.Write(Magic);
        output.WriteByte(FormatVersion);
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        using (var writer = new BinaryWriter(deflate, Encoding.UTF8, leaveOpen: true))
        {
            var header = JsonSerializer.SerializeToUtf8Bytes(FdtdFieldHeader.From(field));
            writer.Write(header.Length);
            writer.Write(header);
            foreach (var map in field.Intensity.Concat(field.Frames))
                WriteHalfs(writer, map);
            if (field.Volume is { } volume)
                foreach (var component in volume.AvailableComponents)
                    WriteHalfs(writer, volume.Components[component]);
        }
        return output.ToArray();
    }

    /// <summary>Decodes bytes produced by <see cref="Encode"/>; throws <see cref="InvalidDataException"/> on bad input.</summary>
    public static FdtdFieldData Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < Magic.Length + 1 || !bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("Not a Lunima field file (bad magic).");
        if (bytes[Magic.Length] != FormatVersion)
            throw new InvalidDataException($"Unsupported field format version {bytes[Magic.Length]}.");

        using var input = new MemoryStream(bytes, Magic.Length + 1, bytes.Length - Magic.Length - 1);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var reader = new BinaryReader(deflate, Encoding.UTF8);
        try
        {
            var headerLength = reader.ReadInt32();
            if (headerLength is <= 0 or > MaxHeaderBytes)
                throw new InvalidDataException($"Field header length {headerLength} is out of range.");
            var header = JsonSerializer.Deserialize<FdtdFieldHeader>(reader.ReadBytes(headerLength))
                         ?? throw new InvalidDataException("Field header is empty.");
            header.EnsureComplete();
            var pixels = header.Width * header.Height;
            var intensity = ReadMaps(reader, header.Wavelengths.Length, pixels);
            var frames = ReadMaps(reader, header.FrameTimes.Length, pixels);
            var field = header.ToField(intensity, frames) with { Volume = ReadVolume(reader, header.Volume) };
            field.Validate();
            return field;
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Field file is truncated.", ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Field header is not valid JSON.", ex);
        }
    }

    private static Volume.FdtdFieldVolume? ReadVolume(BinaryReader reader, Volume.FdtdFieldVolumeHeader? header)
    {
        if (header == null)
            return null;
        header.EnsureComplete();
        var voxels = header.Nx * header.Ny * header.Nz;
        return header.ToVolume(ReadMaps(reader, header.Components.Length, voxels));
    }

    private static void WriteHalfs(BinaryWriter writer, float[] map)
    {
        foreach (var value in map)
            writer.Write((Half)value);
    }

    private static List<float[]> ReadMaps(BinaryReader reader, int count, int pixels)
    {
        var maps = new List<float[]>(count);
        for (int m = 0; m < count; m++)
        {
            var map = new float[pixels];
            for (int i = 0; i < pixels; i++)
                map[i] = (float)reader.ReadHalf();
            maps.Add(map);
        }
        return maps;
    }
}
