namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>Whether an FDTD run simulated a 2D slab approximation or the full 3D structure.</summary>
public enum FdtdDimensionality
{
    /// <summary>2D simulation in the chip plane: fast, approximate (overestimates radiation loss).</summary>
    TwoD,

    /// <summary>Full 3D simulation with the vertical layer stack: accurate, expensive.</summary>
    ThreeD,
}

/// <summary>
/// The "2D"/"3D" tag stored next to every computed S-matrix and field, so results of the
/// two modes are never presented as each other.
/// </summary>
public static class FdtdDimensionalityTag
{
    /// <summary>Tag of a 2D result.</summary>
    public const string TwoD = "2D";

    /// <summary>Tag of a 3D result.</summary>
    public const string ThreeD = "3D";

    /// <summary>Tag for <paramref name="is3D"/>.</summary>
    public static string For(bool is3D) => is3D ? ThreeD : TwoD;

    /// <summary>Tag for <paramref name="dimensionality"/>.</summary>
    public static string For(FdtdDimensionality dimensionality) => For(dimensionality == FdtdDimensionality.ThreeD);

    /// <summary>
    /// The dimensionality of stored data: the explicit tag when present, otherwise the
    /// trailing "2D"/"3D" word of a provenance note written before the tag existed
    /// (e.g. "FDTD Meep 2D"). Null for imported or PDK data that carries neither.
    /// </summary>
    public static string? Resolve(string? tag, string? sourceNote)
    {
        if (Normalise(tag) is { } explicitTag)
            return explicitTag;
        if (string.IsNullOrWhiteSpace(sourceNote))
            return null;
        var lastWord = sourceNote.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];
        return Normalise(lastWord);
    }

    private static string? Normalise(string? tag) => tag?.Trim().ToUpperInvariant() switch
    {
        TwoD => TwoD,
        ThreeD => ThreeD,
        _ => null,
    };
}
