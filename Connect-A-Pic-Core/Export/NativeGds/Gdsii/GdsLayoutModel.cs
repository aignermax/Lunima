namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>A GDS layer/datatype pair (for TEXT elements the second number is the texttype).</summary>
/// <param name="Layer">GDS layer number (0..32767).</param>
/// <param name="DataType">GDS datatype or texttype number (0..32767).</param>
public readonly record struct GdsLayerSpec(int Layer, int DataType);

/// <summary>A point in GDS user units (micrometres), Y axis pointing up.</summary>
/// <param name="X">X coordinate in µm.</param>
/// <param name="Y">Y coordinate in µm.</param>
public readonly record struct GdsLayoutPoint(double X, double Y);

/// <summary>One element of a <see cref="GdsLayoutCell"/>.</summary>
public abstract record GdsLayoutElement;

/// <summary>A filled polygon (GDS BOUNDARY). The ring is closed by the writer when it is open.</summary>
/// <param name="Layer">Layer and datatype.</param>
/// <param name="Points">Polygon vertices in µm; at least three distinct points.</param>
public sealed record GdsBoundaryElement(GdsLayerSpec Layer, IReadOnlyList<GdsLayoutPoint> Points) : GdsLayoutElement;

/// <summary>A centre-line path with a width (GDS PATH).</summary>
/// <param name="Layer">Layer and datatype.</param>
/// <param name="WidthMicrometers">Path width in µm; negative means absolute width (GDS convention).</param>
/// <param name="PathType">GDS path type: 0 flush, 1 round, 2 half-width extension.</param>
/// <param name="Points">Centre-line vertices in µm; at least two points.</param>
public sealed record GdsPathElement(
    GdsLayerSpec Layer, double WidthMicrometers, int PathType, IReadOnlyList<GdsLayoutPoint> Points) : GdsLayoutElement;

/// <summary>A text label (GDS TEXT), e.g. a pin name.</summary>
/// <param name="Layer">Layer and texttype.</param>
/// <param name="Text">Label string; at most 512 characters.</param>
/// <param name="Position">Anchor point in µm.</param>
public sealed record GdsTextElement(GdsLayerSpec Layer, string Text, GdsLayoutPoint Position) : GdsLayoutElement;

/// <summary>
/// A placement of another cell (GDS SREF, or AREF when <see cref="Columns"/> or
/// <see cref="Rows"/> exceed one). GDS semantics: reflect about the X axis first, then
/// magnify, then rotate counter-clockwise, then translate to <see cref="Origin"/>.
/// </summary>
/// <param name="CellName">Name of the referenced cell; it must exist in the same library.</param>
/// <param name="Origin">Placement origin in µm.</param>
/// <param name="AngleDegrees">Counter-clockwise rotation in degrees.</param>
/// <param name="Reflected">True to mirror about the X axis before rotating.</param>
/// <param name="Magnification">Uniform scale factor (1 = none).</param>
public sealed record GdsReferenceElement(
    string CellName, GdsLayoutPoint Origin, double AngleDegrees = 0, bool Reflected = false,
    double Magnification = 1.0) : GdsLayoutElement
{
    /// <summary>Array columns (AREF); 1 for a single placement.</summary>
    public int Columns { get; init; } = 1;

    /// <summary>Array rows (AREF); 1 for a single placement.</summary>
    public int Rows { get; init; } = 1;

    /// <summary>Displacement between two columns, in the parent cell's frame (µm).</summary>
    public GdsLayoutPoint ColumnStep { get; init; }

    /// <summary>Displacement between two rows, in the parent cell's frame (µm).</summary>
    public GdsLayoutPoint RowStep { get; init; }

    /// <summary>True when this reference is written as an AREF.</summary>
    public bool IsArray => Columns > 1 || Rows > 1;
}

/// <summary>A GDS structure: a named list of elements.</summary>
public sealed class GdsLayoutCell
{
    /// <summary>Creates an empty cell.</summary>
    /// <param name="name">Cell name; must be unique within the library.</param>
    public GdsLayoutCell(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
    }

    /// <summary>The cell (structure) name.</summary>
    public string Name { get; }

    /// <summary>The cell's elements in emission order.</summary>
    public List<GdsLayoutElement> Elements { get; } = new();
}

/// <summary>
/// An in-memory GDSII library ready for <see cref="GdsLibraryWriter"/>. Units follow the
/// Nazca export: 1 user unit = 1 µm, 1 database unit = 1 nm.
/// </summary>
public sealed class GdsLayoutLibrary
{
    /// <summary>Database units per user unit: 1 nm grid on µm user units.</summary>
    public const double DatabaseUnitsPerMicrometer = 1000.0;

    /// <summary>Size of one database unit in metres (1 nm).</summary>
    public const double DatabaseUnitInMeters = 1e-9;

    /// <summary>Creates an empty library.</summary>
    /// <param name="name">Library name written to LIBNAME.</param>
    public GdsLayoutLibrary(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
    }

    /// <summary>Library name.</summary>
    public string Name { get; }

    /// <summary>Cells in emission order (referenced cells are conventionally written first).</summary>
    public List<GdsLayoutCell> Cells { get; } = new();

    /// <summary>Returns the cell with <paramref name="name"/>, or null.</summary>
    public GdsLayoutCell? Find(string name) => Cells.Find(c => c.Name == name);
}
