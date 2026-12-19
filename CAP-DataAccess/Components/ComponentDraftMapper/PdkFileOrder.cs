namespace CAP_DataAccess.Components.ComponentDraftMapper;

/// <summary>
/// Platform-independent order of PDK files. Windows lists a folder alphabetically, ext4 and APFS
/// do not; sorting case-insensitively keeps the order Windows users already get on every OS.
/// </summary>
public static class PdkFileOrder
{
    /// <summary>Returns <paramref name="paths"/> sorted by path, ignoring case.</summary>
    public static string[] Sorted(IEnumerable<string> paths) =>
        paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ThenBy(p => p, StringComparer.Ordinal).ToArray();
}
