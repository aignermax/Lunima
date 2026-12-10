using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Writes a field volume as a NumPy <c>.npz</c> archive for the user's own analysis
/// (<c>numpy.load(path)</c>): one float32 array of shape (nz, ny, nx) per component, the
/// voxel-centre coordinates x, y, z in µm, the wavelength and the core's z range.
/// </summary>
public static class FdtdFieldNpzWriter
{
    private static readonly byte[] NpyMagic = { 0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y', 1, 0 };
    private const int NpyAlignment = 64;
    private const int NpyPreambleBytes = 10;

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
    }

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
