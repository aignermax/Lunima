namespace CAP.Avalonia.Services;

/// <summary>
/// Turns a typed file name into the name of a file the web app hands to the user as a download:
/// no folders, the expected extension, never empty.
/// </summary>
public static class DownloadFileName
{
    /// <summary>
    /// The typed name as a plain file name ending in <paramref name="extension"/> (for example
    /// <c>".lun"</c>); <c>null</c> for an empty name or one made of dots only.
    /// </summary>
    public static string? FromTyped(string? typed, string extension)
    {
        var name = Path.GetFileName(typed?.Trim() ?? "");
        if (name.Trim('.').Length == 0)
            return null;
        return name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension;
    }
}
