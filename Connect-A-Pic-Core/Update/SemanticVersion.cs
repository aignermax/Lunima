namespace CAP_Core.Update;

/// <summary>
/// Represents a semantic version (Major.Minor.Patch with an optional pre-release label such as
/// <c>dev.3</c>) ordered by SemVer 2.0 precedence: <c>0.24.0-dev.3</c> &gt; <c>0.23.0</c> and
/// <c>0.24.0</c> &gt; <c>0.24.0-dev.9</c>. Build metadata (<c>+sha</c>) is ignored.
/// </summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
{
    /// <summary>Gets the major version component.</summary>
    public int Major { get; }

    /// <summary>Gets the minor version component.</summary>
    public int Minor { get; }

    /// <summary>Gets the patch version component.</summary>
    public int Patch { get; }

    /// <summary>Gets the pre-release label without the leading dash (e.g. "dev.3"), or "" for a release.</summary>
    public string PreRelease { get; }

    /// <summary>Gets whether this version carries a pre-release label.</summary>
    public bool IsPrerelease => PreRelease.Length > 0;

    /// <summary>Initializes a new instance of <see cref="SemanticVersion"/>.</summary>
    public SemanticVersion(int major, int minor, int patch, string preRelease = "")
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = preRelease ?? "";
        if (PreRelease.Length > 0 && !IsValidPreRelease(PreRelease))
            throw new FormatException($"Invalid pre-release label: '{preRelease}'");
    }

    /// <summary>
    /// Parses a version string in the format "X.Y.Z", "vX.Y.Z" or "X.Y.Z-label" (e.g. "0.25.0-dev.3").
    /// A missing patch component means 0; build metadata after '+' is ignored.
    /// </summary>
    /// <exception cref="FormatException">Thrown if the string is not a valid version.</exception>
    public static SemanticVersion Parse(string version)
    {
        var trimmed = version.TrimStart('v', 'V');
        var plus = trimmed.IndexOf('+');
        if (plus >= 0) trimmed = trimmed[..plus];
        var dash = trimmed.IndexOf('-');
        var core = dash >= 0 ? trimmed[..dash] : trimmed;
        var preRelease = dash >= 0 ? trimmed[(dash + 1)..] : "";
        var parts = core.Split('.');

        if (parts.Length < 2)
            throw new FormatException($"Invalid semantic version format: '{version}'");

        var major = ParseComponent(parts[0], "major", version);
        var minor = ParseComponent(parts[1], "minor", version);
        var patch = parts.Length >= 3 ? ParseComponent(parts[2], "patch", version) : 0;
        if (dash >= 0 && !IsValidPreRelease(preRelease))
            throw new FormatException($"Invalid pre-release label in version: '{version}'");

        return new SemanticVersion(major, minor, patch, preRelease);
    }

    /// <summary>
    /// Attempts to parse a version string. Returns false if the format is invalid.
    /// </summary>
    public static bool TryParse(string? version, out SemanticVersion? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(version))
            return false;

        try
        {
            result = Parse(version);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        if (Major != other.Major) return Major.CompareTo(other.Major);
        if (Minor != other.Minor) return Minor.CompareTo(other.Minor);
        if (Patch != other.Patch) return Patch.CompareTo(other.Patch);
        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    /// <inheritdoc/>
    public bool Equals(SemanticVersion? other) => CompareTo(other) == 0;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SemanticVersion v && Equals(v);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, PreRelease);

    /// <inheritdoc/>
    public override string ToString() =>
        IsPrerelease ? $"{Major}.{Minor}.{Patch}-{PreRelease}" : $"{Major}.{Minor}.{Patch}";

    /// <summary>Returns true if <paramref name="a"/> is greater than <paramref name="b"/>.</summary>
    public static bool operator >(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) > 0;

    /// <summary>Returns true if <paramref name="a"/> is less than <paramref name="b"/>.</summary>
    public static bool operator <(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) < 0;

    /// <summary>Returns true if <paramref name="a"/> is greater than or equal to <paramref name="b"/>.</summary>
    public static bool operator >=(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) >= 0;

    /// <summary>Returns true if <paramref name="a"/> is less than or equal to <paramref name="b"/>.</summary>
    public static bool operator <=(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) <= 0;

    private static int ParseComponent(string text, string name, string version) =>
        int.TryParse(text, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"Invalid {name} component in version: '{version}'");

    private static bool IsValidPreRelease(string label) =>
        label.Split('.').All(id => id.Length > 0
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            && !(id.Length > 1 && id[0] == '0' && id.All(char.IsAsciiDigit)));

    /// <summary>SemVer 2.0 §11: a release outranks its pre-releases; identifiers compare left to right.</summary>
    private static int ComparePreRelease(string a, string b)
    {
        if (a == b) return 0;
        if (a.Length == 0) return 1;
        if (b.Length == 0) return -1;
        var left = a.Split('.');
        var right = b.Split('.');
        for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var order = CompareIdentifier(left[i], right[i]);
            if (order != 0) return order;
        }
        return left.Length.CompareTo(right.Length);
    }

    private static int CompareIdentifier(string a, string b)
    {
        var aNumeric = a.All(char.IsAsciiDigit);
        var bNumeric = b.All(char.IsAsciiDigit);
        if (aNumeric && bNumeric)
        {
            var byLength = a.Length.CompareTo(b.Length);
            return byLength != 0 ? byLength : Math.Sign(string.CompareOrdinal(a, b));
        }
        if (aNumeric) return -1;
        if (bNumeric) return 1;
        return Math.Sign(string.CompareOrdinal(a, b));
    }
}
