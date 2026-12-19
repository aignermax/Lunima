namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>
/// Serialises a <see cref="GdsLayoutLibrary"/> to a GDSII stream (version 600). Output is
/// deterministic: fixed timestamps, cells and elements in model order, coordinates snapped
/// to the 1 nm database grid with <see cref="MidpointRounding.AwayFromZero"/>.
/// </summary>
public static class GdsLibraryWriter
{
    /// <summary>GDSII stream version written to HEADER.</summary>
    public const short StreamVersion = 600;

    /// <summary>Most vertices one XY record can hold: (65534 − 4) / 8 bytes.</summary>
    public const int MaxXyPoints = 8191;

    /// <summary>Longest TEXT string the format allows.</summary>
    public const int MaxTextLength = 512;

    /// <summary>Largest layer, datatype or texttype number a 16-bit GDS record holds.</summary>
    public const int MaxLayerNumber = short.MaxValue;

    /// <summary>STRANS bit for a reflection about the X axis.</summary>
    public const ushort ReflectionBit = 0x8000;

    /// <summary>
    /// Fixed modification/access timestamp (2000-01-01 00:00:00) so the same design always
    /// produces a byte-identical file.
    /// </summary>
    private static readonly short[] DeterministicTimestamps = { 2000, 1, 1, 0, 0, 0, 2000, 1, 1, 0, 0, 0 };

    /// <summary>Writes <paramref name="library"/> to <paramref name="stream"/>.</summary>
    /// <exception cref="InvalidOperationException">An element violates a GDSII limit.</exception>
    public static void Write(GdsLayoutLibrary library, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        var writer = new GdsRecordWriter(stream);
        writer.WriteInt16(GdsRecordType.Header, StreamVersion);
        writer.WriteInt16(GdsRecordType.BgnLib, DeterministicTimestamps);
        writer.WriteAscii(GdsRecordType.LibName, library.Name);
        writer.WriteReal8(GdsRecordType.Units,
            1.0 / GdsLayoutLibrary.DatabaseUnitsPerMicrometer, GdsLayoutLibrary.DatabaseUnitInMeters);
        foreach (var cell in library.Cells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteCell(writer, cell);
        }
        writer.WriteEmpty(GdsRecordType.EndLib);
    }

    /// <summary>Serialises <paramref name="library"/> into a new byte array.</summary>
    public static byte[] ToBytes(GdsLayoutLibrary library, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        Write(library, buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>Converts µm to database units on the 1 nm grid.</summary>
    /// <exception cref="InvalidOperationException">The value is NaN, infinite or outside the 32-bit range.</exception>
    public static int ToDatabaseUnits(double micrometers)
    {
        if (!double.IsFinite(micrometers))
            throw new InvalidOperationException($"Coordinate {micrometers} µm is not a finite number.");
        var scaled = Math.Round(micrometers * GdsLayoutLibrary.DatabaseUnitsPerMicrometer, MidpointRounding.AwayFromZero);
        if (scaled is > int.MaxValue or < int.MinValue)
            throw new InvalidOperationException($"Coordinate {micrometers} µm exceeds the GDS 32-bit range.");
        return (int)scaled;
    }

    private static void WriteCell(GdsRecordWriter writer, GdsLayoutCell cell)
    {
        writer.WriteInt16(GdsRecordType.BgnStr, DeterministicTimestamps);
        writer.WriteAscii(GdsRecordType.StrName, cell.Name);
        foreach (var element in cell.Elements)
        {
            switch (element)
            {
                case GdsBoundaryElement boundary: WriteBoundary(writer, boundary); break;
                case GdsPathElement path: WritePath(writer, path); break;
                case GdsTextElement text: WriteText(writer, text); break;
                case GdsReferenceElement reference: WriteReference(writer, reference); break;
                default: throw new InvalidOperationException($"Unknown GDS element {element.GetType().Name}.");
            }
        }
        writer.WriteEmpty(GdsRecordType.EndStr);
    }

    private static void WriteBoundary(GdsRecordWriter writer, GdsBoundaryElement boundary)
    {
        var ring = SnapRing(boundary.Points);
        if (ring.Count < 8)
            throw new InvalidOperationException("A GDS boundary needs at least three distinct vertices.");
        if (ring.Count / 2 > MaxXyPoints)
            throw new InvalidOperationException($"GDS boundary with {ring.Count / 2} vertices exceeds {MaxXyPoints}.");
        writer.WriteEmpty(GdsRecordType.Boundary);
        WriteLayer(writer, boundary.Layer, GdsRecordType.DataType);
        writer.WriteInt32(GdsRecordType.Xy, ring);
        writer.WriteEmpty(GdsRecordType.EndEl);
    }

    private static void WritePath(GdsRecordWriter writer, GdsPathElement path)
    {
        if (path.Points.Count < 2)
            throw new InvalidOperationException("A GDS path needs at least two vertices.");
        writer.WriteEmpty(GdsRecordType.Path);
        WriteLayer(writer, path.Layer, GdsRecordType.DataType);
        writer.WriteInt16(GdsRecordType.PathType, (short)path.PathType);
        writer.WriteInt32(GdsRecordType.Width, new[] { ToDatabaseUnits(path.WidthMicrometers) });
        WriteXy(writer, path.Points);
        writer.WriteEmpty(GdsRecordType.EndEl);
    }

    private static void WriteText(GdsRecordWriter writer, GdsTextElement text)
    {
        if (text.Text.Length > MaxTextLength)
            throw new InvalidOperationException($"GDS text longer than {MaxTextLength} characters.");
        writer.WriteEmpty(GdsRecordType.Text);
        WriteLayer(writer, text.Layer, GdsRecordType.TextType);
        WriteXy(writer, new[] { text.Position });
        writer.WriteAscii(GdsRecordType.String, text.Text);
        writer.WriteEmpty(GdsRecordType.EndEl);
    }

    private static void WriteReference(GdsRecordWriter writer, GdsReferenceElement reference)
    {
        writer.WriteEmpty(reference.IsArray ? GdsRecordType.Aref : GdsRecordType.Sref);
        writer.WriteAscii(GdsRecordType.SName, reference.CellName);
        WriteTransform(writer, reference);
        if (!reference.IsArray)
        {
            WriteXy(writer, new[] { reference.Origin });
        }
        else
        {
            writer.WriteInt16(GdsRecordType.ColRow, (short)reference.Columns, (short)reference.Rows);
            var o = reference.Origin;
            WriteXy(writer, new[]
            {
                o,
                new GdsLayoutPoint(o.X + reference.Columns * reference.ColumnStep.X, o.Y + reference.Columns * reference.ColumnStep.Y),
                new GdsLayoutPoint(o.X + reference.Rows * reference.RowStep.X, o.Y + reference.Rows * reference.RowStep.Y),
            });
        }
        writer.WriteEmpty(GdsRecordType.EndEl);
    }

    private static void WriteTransform(GdsRecordWriter writer, GdsReferenceElement reference)
    {
        var angle = NormalizeAngle(reference.AngleDegrees);
        var hasMag = Math.Abs(reference.Magnification - 1.0) > 1e-12;
        if (!reference.Reflected && angle == 0 && !hasMag)
            return;
        writer.WriteBitArray(GdsRecordType.STrans, reference.Reflected ? ReflectionBit : (ushort)0);
        if (hasMag)
            writer.WriteReal8(GdsRecordType.Mag, reference.Magnification);
        if (angle != 0)
            writer.WriteReal8(GdsRecordType.Angle, angle);
    }

    /// <summary>Maps an angle to [0, 360) and snaps float noise (e.g. 359.9999999) to the grid.</summary>
    private static double NormalizeAngle(double degrees)
    {
        var normalized = degrees % 360.0;
        if (normalized < 0) normalized += 360.0;
        var snapped = Math.Round(normalized, 9);
        return snapped >= 360.0 ? 0.0 : snapped;
    }

    /// <summary>True when both numbers fit a GDS LAYER / DATATYPE record (0..32767).</summary>
    public static bool IsValidLayer(GdsLayerSpec layer) =>
        layer.Layer is >= 0 and <= MaxLayerNumber && layer.DataType is >= 0 and <= MaxLayerNumber;

    private static void WriteLayer(GdsRecordWriter writer, GdsLayerSpec layer, GdsRecordType secondRecord)
    {
        if (!IsValidLayer(layer))
            throw new InvalidOperationException(
                $"GDS layer {layer.Layer}/{layer.DataType} is outside 0..{MaxLayerNumber}.");
        writer.WriteInt16(GdsRecordType.Layer, (short)layer.Layer);
        writer.WriteInt16(secondRecord, (short)layer.DataType);
    }

    private static void WriteXy(GdsRecordWriter writer, IReadOnlyList<GdsLayoutPoint> points)
    {
        if (points.Count > MaxXyPoints)
            throw new InvalidOperationException($"GDS element with {points.Count} vertices exceeds {MaxXyPoints}.");
        var values = new int[points.Count * 2];
        for (var i = 0; i < points.Count; i++)
        {
            values[i * 2] = ToDatabaseUnits(points[i].X);
            values[i * 2 + 1] = ToDatabaseUnits(points[i].Y);
        }
        writer.WriteInt32(GdsRecordType.Xy, values);
    }

    /// <summary>
    /// Snaps a ring to the database grid, drops consecutive duplicates the snapping creates
    /// and closes it (first vertex repeated), as interleaved x/y database units.
    /// </summary>
    internal static List<int> SnapRing(IReadOnlyList<GdsLayoutPoint> points)
    {
        var ring = new List<int>(points.Count * 2 + 2);
        foreach (var point in points)
        {
            int x = ToDatabaseUnits(point.X), y = ToDatabaseUnits(point.Y);
            if (ring.Count >= 2 && ring[^2] == x && ring[^1] == y)
                continue;
            ring.Add(x);
            ring.Add(y);
        }
        if (ring.Count >= 2 && (ring[0] != ring[^2] || ring[1] != ring[^1]))
        {
            ring.Add(ring[0]);
            ring.Add(ring[1]);
        }
        return ring;
    }
}
