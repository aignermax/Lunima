using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CAP_Core.DesignText;

/// <summary>
/// Turns component identifiers into stable, readable instance names: letters, digits and
/// underscores only, unique within one document. The same identifiers always give the same
/// names, so the text stays stable while the design changes elsewhere.
/// </summary>
public static class DesignTextNaming
{
    /// <summary>Name used when an identifier has no usable character.</summary>
    public const string FallbackName = "instance";

    /// <summary>Assigns a unique name to every identifier, in order.</summary>
    public static IReadOnlyList<string> Assign(IEnumerable<string?> identifiers)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var names = new List<string>();
        foreach (var identifier in identifiers)
        {
            var name = Sanitize(identifier);
            var candidate = name;
            for (var suffix = 2; !used.Add(candidate); suffix++)
                candidate = name + "_" + suffix.ToString(CultureInfo.InvariantCulture);
            names.Add(candidate);
        }
        return names;
    }

    /// <summary>True when a name is already in the sanitized form (what new instances must use).</summary>
    public static bool IsValidName(string name) => name.Length > 0 && Sanitize(name) == name;

    /// <summary>Replaces every run of unsupported characters by one underscore.</summary>
    public static string Sanitize(string? identifier)
    {
        var sb = new StringBuilder();
        foreach (var ch in identifier ?? "")
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch == '_')
                sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '_')
                sb.Append('_');
        }
        var name = sb.ToString().Trim('_');
        return name.Length == 0 ? FallbackName : name;
    }
}
