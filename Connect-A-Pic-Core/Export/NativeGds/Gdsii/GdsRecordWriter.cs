using System.Buffers.Binary;
using System.Text;

namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>
/// Low-level GDSII stream record writer: big-endian record headers and payloads, 8-byte
/// excess-64 reals, even-padded ASCII strings. Knows nothing about cells or geometry.
/// </summary>
public sealed class GdsRecordWriter
{
    /// <summary>Largest record: the 16-bit length field includes the 4-byte header.</summary>
    public const int MaxRecordBytes = 65534;

    private readonly Stream _stream;

    /// <summary>Creates a writer over <paramref name="stream"/>; the caller owns the stream.</summary>
    public GdsRecordWriter(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _stream = stream;
    }

    /// <summary>Writes a record without payload (e.g. ENDEL, ENDSTR).</summary>
    public void WriteEmpty(GdsRecordType type) => WriteRecord(type, GdsDataType.None, ReadOnlySpan<byte>.Empty);

    /// <summary>Writes a record of 2-byte signed integers.</summary>
    public void WriteInt16(GdsRecordType type, params short[] values)
    {
        var payload = new byte[values.Length * 2];
        for (var i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteInt16BigEndian(payload.AsSpan(i * 2), values[i]);
        WriteRecord(type, GdsDataType.Int16, payload);
    }

    /// <summary>Writes a record of 4-byte signed integers.</summary>
    public void WriteInt32(GdsRecordType type, IReadOnlyList<int> values)
    {
        var payload = new byte[values.Count * 4];
        for (var i = 0; i < values.Count; i++)
            BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(i * 4), values[i]);
        WriteRecord(type, GdsDataType.Int32, payload);
    }

    /// <summary>Writes a record of 8-byte excess-64 reals.</summary>
    public void WriteReal8(GdsRecordType type, params double[] values)
    {
        var payload = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(i * 8), ToReal8(values[i]));
        WriteRecord(type, GdsDataType.Real8, payload);
    }

    /// <summary>Writes a 2-byte bit-array record (STRANS, PRESENTATION).</summary>
    public void WriteBitArray(GdsRecordType type, ushort bits)
    {
        Span<byte> payload = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(payload, bits);
        WriteRecord(type, GdsDataType.BitArray, payload);
    }

    /// <summary>Writes an ASCII string record, padded with a NUL to an even length.</summary>
    /// <exception cref="ArgumentException">The string contains non-ASCII characters.</exception>
    public void WriteAscii(GdsRecordType type, string value)
    {
        if (value.Any(c => c > 0x7E || c < 0x20))
            throw new ArgumentException($"GDS strings must be printable ASCII: '{value}'.", nameof(value));
        var bytes = Encoding.ASCII.GetBytes(value);
        var payload = new byte[bytes.Length + (bytes.Length % 2)];
        bytes.CopyTo(payload, 0);
        WriteRecord(type, GdsDataType.Ascii, payload);
    }

    /// <summary>
    /// Converts an IEEE double to the GDSII 8-byte real: sign bit, 7-bit excess-64
    /// base-16 exponent, 56-bit mantissa with value = mantissa / 2^56 × 16^(exp − 64).
    /// </summary>
    public static ulong ToReal8(double value)
    {
        if (value == 0 || double.IsNaN(value))
            return 0;
        if (double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), "GDS reals cannot be infinite.");

        ulong sign = value < 0 ? 1UL << 63 : 0;
        var magnitude = Math.Abs(value);
        var exponent = 0;
        while (magnitude >= 1) { magnitude /= 16; exponent++; }
        while (magnitude < 1.0 / 16) { magnitude *= 16; exponent--; }

        var mantissa = (ulong)Math.Round(magnitude * Math.Pow(2, 56));
        if (mantissa >= 1UL << 56) { mantissa >>= 4; exponent++; }
        if (exponent + 64 is < 0 or > 127)
            throw new ArgumentOutOfRangeException(nameof(value), "Value outside the GDS real range.");
        return sign | ((ulong)(exponent + 64) << 56) | mantissa;
    }

    /// <summary>Inverse of <see cref="ToReal8"/>; used by tests and diagnostics.</summary>
    public static double FromReal8(ulong bits)
    {
        if ((bits & ~(1UL << 63)) == 0)
            return 0;
        var exponent = (int)((bits >> 56) & 0x7F) - 64;
        var mantissa = bits & ((1UL << 56) - 1);
        var value = mantissa / Math.Pow(2, 56) * Math.Pow(16, exponent);
        return (bits >> 63) == 1 ? -value : value;
    }

    private void WriteRecord(GdsRecordType type, GdsDataType dataType, ReadOnlySpan<byte> payload)
    {
        var length = payload.Length + 4;
        if (length > MaxRecordBytes)
            throw new InvalidOperationException($"GDS record {type} exceeds {MaxRecordBytes} bytes ({length}).");
        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)length);
        header[2] = (byte)type;
        header[3] = (byte)dataType;
        _stream.Write(header);
        _stream.Write(payload);
    }
}

/// <summary>GDSII record type codes (high byte of the record id).</summary>
public enum GdsRecordType : byte
{
    /// <summary>Stream format version.</summary>
    Header = 0x00,
    /// <summary>Library begin with timestamps.</summary>
    BgnLib = 0x01,
    /// <summary>Library name.</summary>
    LibName = 0x02,
    /// <summary>User and database units.</summary>
    Units = 0x03,
    /// <summary>Library end.</summary>
    EndLib = 0x04,
    /// <summary>Structure begin with timestamps.</summary>
    BgnStr = 0x05,
    /// <summary>Structure name.</summary>
    StrName = 0x06,
    /// <summary>Structure end.</summary>
    EndStr = 0x07,
    /// <summary>Polygon element.</summary>
    Boundary = 0x08,
    /// <summary>Path element.</summary>
    Path = 0x09,
    /// <summary>Single structure reference.</summary>
    Sref = 0x0A,
    /// <summary>Array structure reference.</summary>
    Aref = 0x0B,
    /// <summary>Text element.</summary>
    Text = 0x0C,
    /// <summary>Element layer.</summary>
    Layer = 0x0D,
    /// <summary>Element datatype.</summary>
    DataType = 0x0E,
    /// <summary>Path width.</summary>
    Width = 0x0F,
    /// <summary>Element coordinates.</summary>
    Xy = 0x10,
    /// <summary>Element end.</summary>
    EndEl = 0x11,
    /// <summary>Referenced structure name.</summary>
    SName = 0x12,
    /// <summary>Array columns and rows.</summary>
    ColRow = 0x13,
    /// <summary>Text type.</summary>
    TextType = 0x16,
    /// <summary>Text presentation flags.</summary>
    Presentation = 0x17,
    /// <summary>Text string.</summary>
    String = 0x19,
    /// <summary>Reference/text transform flags.</summary>
    STrans = 0x1A,
    /// <summary>Magnification.</summary>
    Mag = 0x1B,
    /// <summary>Rotation angle in degrees.</summary>
    Angle = 0x1C,
    /// <summary>Path end style.</summary>
    PathType = 0x21,
}

/// <summary>GDSII payload data type codes (low byte of the record id).</summary>
public enum GdsDataType : byte
{
    /// <summary>No payload.</summary>
    None = 0x00,
    /// <summary>2-byte bit array.</summary>
    BitArray = 0x01,
    /// <summary>2-byte signed integers.</summary>
    Int16 = 0x02,
    /// <summary>4-byte signed integers.</summary>
    Int32 = 0x03,
    /// <summary>8-byte excess-64 reals.</summary>
    Real8 = 0x05,
    /// <summary>ASCII string.</summary>
    Ascii = 0x06,
}
