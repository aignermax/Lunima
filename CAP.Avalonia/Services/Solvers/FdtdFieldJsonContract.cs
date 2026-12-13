using System.Text.Json;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>
/// Reads the optional <c>"field"</c> object of the FDTD bridge output (written by
/// <c>scripts/fdtd_field_capture.py</c>): grid, extent, base64 float16 maps and the
/// port flux of the same run. The solver does not know the outline it was given,
/// so the caller passes the request geometry to attach.
/// </summary>
public static class FdtdFieldJsonContract
{
    /// <summary>
    /// Parses <paramref name="root"/>'s field, or returns null when the run carried none.
    /// A malformed field is reported in <paramref name="error"/> and dropped; it never
    /// fails the S-matrix it came with.
    /// </summary>
    public static FdtdFieldData? TryRead(
        JsonElement root, IReadOnlyList<FdtdPolygon> outline, string sourceLabel, out string? error)
    {
        error = null;
        try
        {
            error = root.TryGetProperty("field_error", out var fe) ? fe.GetString() : null;
            if (!root.TryGetProperty("field", out var f) || f.ValueKind == JsonValueKind.Null)
                return null;
            if (f.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Field must be an object.");
            var field = Read(f, outline, sourceLabel, root.TryGetProperty("is_3d", out var d) && d.GetBoolean());
            if (field.Wavelengths.Count == 0)
                throw new InvalidDataException("Field has no wavelength samples.");
            field.Validate();
            field = ReadAnimation(f, field);
            var volume = FdtdFieldVolumeJsonContract.TryRead(f, out var volumeError);
            error ??= volumeError;
            if (volume != null)
                return field with { Volume = volume };
            return field;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or KeyNotFoundException
                                       or InvalidOperationException or OverflowException)
        {
            error = $"Malformed field data: {ex.Message}";
            return null;
        }
    }

    private static FdtdFieldData Read(JsonElement f, IReadOnlyList<FdtdPolygon> outline, string sourceLabel, bool is3D) => new()
    {
        Width = f.GetProperty("width").GetInt32(),
        Height = f.GetProperty("height").GetInt32(),
        MinX = f.GetProperty("x_min").GetDouble(),
        MinY = f.GetProperty("y_min").GetDouble(),
        MaxX = f.GetProperty("x_max").GetDouble(),
        MaxY = f.GetProperty("y_max").GetDouble(),
        Is3D = is3D,
        SliceZ = f.TryGetProperty("slice_z", out var z) ? z.GetDouble() : null,
        ExcitedPort = f.GetProperty("excited_port").GetString() ?? string.Empty,
        Wavelengths = Doubles(f.GetProperty("wavelengths")),
        Intensity = Maps(f.GetProperty("intensity_f16")),
        PortPower = ReadPortPower(f),
        Outline = outline,
        SourceLabel = sourceLabel,
    };

    private static FdtdFieldData ReadAnimation(JsonElement json, FdtdFieldData field)
    {
        try
        {
            var frames = json.GetProperty("frames_f16");
            var times = json.GetProperty("frame_times");
            const int maximumTidy3dFrames = 48;
            if (field.SourceLabel == "Tidy3D 3D" &&
                (frames.GetArrayLength() > maximumTidy3dFrames ||
                 (long)field.PixelCount * (frames.GetArrayLength() + field.Intensity.Count) * sizeof(float)
                    > FdtdFieldBudget.MaxEncodedBytes))
                return field;
            var encodedMapLength = checked((field.PixelCount * 2 + 2) / 3 * 4);
            if (frames.EnumerateArray().Any(frame => frame.GetString()?.Length != encodedMapLength))
                return field;
            var unit = json.TryGetProperty("frame_time_unit", out var u) ? u.GetString() : "um/c";
            var animated = field with
            {
                Frames = Maps(frames), FrameTimes = Doubles(times), FrameTimeUnit = unit ?? "",
                SnapshotComponent = json.GetProperty("snapshot_component").GetString() ?? ""
            };
            animated.Validate();
            if (animated.FrameTimes.Any(t => t < 0) ||
                animated.FrameTimes.Zip(animated.FrameTimes.Skip(1)).Any(pair => pair.First >= pair.Second) ||
                (unit != "s" && unit != "um/c") ||
                (field.SourceLabel == "Tidy3D 3D" && (unit != "s" || animated.SnapshotComponent != "Hz")))
                return field;
            return animated;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or KeyNotFoundException
                                       or InvalidOperationException or OverflowException)
        {
            return field;
        }
    }

    private static FdtdFieldPortPower? ReadPortPower(JsonElement f)
    {
        if (!f.TryGetProperty("port_power", out var p) || p.ValueKind != JsonValueKind.Object)
            return null;
        return new FdtdFieldPortPower(
            p.GetProperty("input_port").GetString() ?? string.Empty,
            p.GetProperty("output_port").GetString() ?? string.Empty,
            p.GetProperty("wavelength").GetDouble(),
            OptionalFlux(p, "input_flux"),
            OptionalFlux(p, "output_flux"),
            p.GetProperty("input_mode_power").GetDouble(),
            p.GetProperty("output_mode_power").GetDouble());
    }

    private static double OptionalFlux(JsonElement p, string name) =>
        p.GetProperty(name).ValueKind == JsonValueKind.Null ? double.NaN : p.GetProperty(name).GetDouble();

    private static IReadOnlyList<double> Doubles(JsonElement array) =>
        array.EnumerateArray().Select(v => v.GetDouble()).ToList();

    private static IReadOnlyList<float[]> Maps(JsonElement array) =>
        array.EnumerateArray().Select(v => DecodeHalfs(v.GetString() ?? string.Empty)).ToList();

    /// <summary>Decodes base64 little-endian float16 into floats.</summary>
    internal static float[] DecodeHalfs(string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        if (bytes.Length % 2 != 0)
            throw new InvalidDataException("float16 payload has an odd byte count.");
        var values = new float[bytes.Length / 2];
        for (int i = 0; i < values.Length; i++)
            values[i] = (float)System.Buffers.Binary.BinaryPrimitives.ReadHalfLittleEndian(bytes.AsSpan(i * 2));
        return values;
    }
}
