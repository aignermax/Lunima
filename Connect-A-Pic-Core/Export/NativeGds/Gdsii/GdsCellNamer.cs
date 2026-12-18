using System.Text;

namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>
/// Hands out unique, GDS-safe cell names. Characters outside letters, digits and
/// <c>_ . $ ?</c> become '_'; a name already taken gets a deterministic <c>_2</c>, <c>_3</c>… suffix.
/// </summary>
public sealed class GdsCellNamer
{
    /// <summary>Longest name handed out; well inside what KLayout, gdstk and Nazca accept.</summary>
    public const int MaxNameLength = 120;

    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    /// <summary>Marks <paramref name="name"/> as taken without changing it (e.g. the top cell).</summary>
    /// <returns>False when the name was already taken.</returns>
    public bool Reserve(string name) => _used.Add(name);

    /// <summary>Returns a sanitized variant of <paramref name="desired"/> that no earlier call returned.</summary>
    public string Unique(string desired)
    {
        var baseName = Sanitize(desired);
        var name = baseName;
        for (var n = 2; !_used.Add(name); n++)
            name = $"{baseName}_{n}";
        return name;
    }

    /// <summary>Replaces characters GDS tools reject and trims the length; never empty.</summary>
    public static string Sanitize(string? name)
    {
        var sb = new StringBuilder();
        foreach (var c in name ?? string.Empty)
            sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '$' or '?' ? c : '_');
        var sanitized = sb.Length == 0 ? "cell" : sb.ToString();
        return sanitized.Length <= MaxNameLength ? sanitized : sanitized[..MaxNameLength];
    }
}
