namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>
/// Stores a design received through a link where the editor opens files from. Each desktop process
/// has its own folder, so two running instances never write the same file.
/// </summary>
public static class SharedDesignFile
{
    private const string FolderName = "lunima-shared";
    private const string FileName = "Shared design.lun";

    /// <summary>Writes <paramref name="designJson"/>; returns its path, or <c>null</c> with <paramref name="error"/> set.</summary>
    public static string? TryWrite(string designJson, out string? error)
    {
        try
        {
            var folder = OperatingSystem.IsBrowser()
                ? Path.Combine(Path.GetTempPath(), FolderName)
                : Path.Combine(Path.GetTempPath(), FolderName, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName);
            File.WriteAllText(path, designJson);
            error = null;
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return null;
        }
    }
}
