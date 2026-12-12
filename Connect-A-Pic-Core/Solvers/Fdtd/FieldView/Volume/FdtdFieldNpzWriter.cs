using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Writes a field volume as a NumPy <c>.npz</c> archive for the user's own analysis
/// (<c>numpy.load(path)</c>): one float32 array of shape (nz, ny, nx) per component, the
/// axis order (<c>axes</c> = ['z', 'y', 'x']), voxel spacing and first voxel centre in that
/// order, the voxel-centre coordinates x, y, z in µm, the wavelength, the core's z range and
/// a JSON <c>metadata</c> string saying what the values are (units, normalisation, float16
/// origin, real part only).
/// </summary>
public static class FdtdFieldNpzWriter
{
    private static readonly byte[] NpyMagic = { 0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y', 1, 0 };
    private const int NpyAlignment = 64;
    private const int NpyPreambleBytes = 10;

    /// <summary>Axis order of every component array.</summary>
    public static readonly IReadOnlyList<string> Axes = new[] { "z", "y", "x" };

    /// <summary>Array name of a component inside the archive ("|E|²" becomes "E_intensity").</summary>
    public static string ArrayName(string component) => component switch
    {
        FdtdFieldVolume.ElectricIntensity => "E_intensity",
        FdtdFieldVolume.MagneticIntensity => "H_intensity",
        _ => component,
    };

    /// <summary>Writes <paramref name="volume"/> to <paramref name="output"/>.</summary>
    public static void Write(Stream output, FdtdFieldVolume volume)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(volume);
        volume.Validate();
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var shape = $"({volume.Nz}, {volume.Ny}, {volume.Nx})";
        foreach (var component in volume.AvailableComponents)
            Add(zip, ArrayName(component), "<f4", shape, Floats(volume.Components[component]));
        Add(zip, "x_um", "<f8", $"({volume.Nx},)", Doubles(Axis(volume, FdtdVolumeAxis.X)));
        Add(zip, "y_um", "<f8", $"({volume.Ny},)", Doubles(Axis(volume, FdtdVolumeAxis.Y)));
        Add(zip, "z_um", "<f8", $"({volume.Nz},)", Doubles(Axis(volume, FdtdVolumeAxis.Z)));
        Add(zip, "wavelength_um", "<f8", "()", Doubles(new[] { volume.WavelengthUm }));
        Add(zip, "core_z_um", "<f8", "(2,)", Doubles(new[] { volume.CoreMinZ, volume.CoreMaxZ }));
        var zyx = new[] { FdtdVolumeAxis.Z, FdtdVolumeAxis.Y, FdtdVolumeAxis.X };
        Add(zip, "axes", "<U1", "(3,)", Utf32(string.Concat(Axes)));
        Add(zip, "spacing_um", "<f8", "(3,)", Doubles(zyx.Select(a => Spacing(volume, a)).ToArray()));
        Add(zip, "origin_um", "<f8", "(3,)", Doubles(zyx.Select(a => volume.Coordinate(a, 0)).ToArray()));
        var metadata = FdtdFieldNpzMetadata.Json(volume, Axes);
        Add(zip, "metadata", $"<U{metadata.Length}", "()", Utf32(metadata));
    }

    private static double Spacing(FdtdFieldVolume volume, FdtdVolumeAxis axis)
    {
        var (min, max, count) = volume.Extent(axis);
        return (max - min) / count;
    }

    /// <summary>NumPy unicode ('&lt;U') data: UTF-32 little-endian code points.</summary>
    private static byte[] Utf32(string text) => new UTF32Encoding(bigEndian: false, byteOrderMark: false).GetBytes(text);

    /// <summary>The NPY v1.0 header of an array, padded so the data starts 64-byte aligned.</summary>
    internal static byte[] NpyHeader(string descr, string shape)
    {
        var dict = string.Format(CultureInfo.InvariantCulture,
            "{{'descr': '{0}', 'fortran_order': False, 'shape': {1}, }}", descr, shape);
        var padding = NpyAlignment - (NpyPreambleBytes + dict.Length + 1) % NpyAlignment;
        var text = dict + new string(' ', padding % NpyAlignment) + "\n";
        var header = new byte[NpyPreambleBytes + text.Length];
        NpyMagic.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)text.Length);
        Encoding.ASCII.GetBytes(text).CopyTo(header, NpyPreambleBytes);
        return header;
    }

    private static void Add(ZipArchive zip, string name, string descr, string shape, byte[] data)
    {
        using var entry = zip.CreateEntry(name + ".npy", CompressionLevel.Optimal).Open();
        entry.Write(NpyHeader(descr, shape));
        entry.Write(data);
    }

    private static double[] Axis(FdtdFieldVolume volume, FdtdVolumeAxis axis) =>
        Enumerable.Range(0, volume.Extent(axis).Count).Select(n => volume.Coordinate(axis, n)).ToArray();

    private static byte[] Floats(float[] values)
    {
        var bytes = new byte[values.Length * sizeof(float)];
        for (int n = 0; n < values.Length; n++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(n * sizeof(float)), values[n]);
        return bytes;
    }

    private static byte[] Doubles(double[] values)
    {
        var bytes = new byte[values.Length * sizeof(double)];
        for (int n = 0; n < values.Length; n++)
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(n * sizeof(double)), values[n]);
        return bytes;
    }
}
