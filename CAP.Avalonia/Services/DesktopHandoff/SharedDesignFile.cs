using System.Globalization;

namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>
/// Stores a design received through a link where the editor opens files from: a fresh folder per
/// design inside the user's own app-data folder (never the shared temp folder, where another user
/// could plant files), readable only by the user. Folders older than a day are removed.
/// </summary>
public static class SharedDesignFile
{
    private const string AppFolderName = "Lunima";
    private const string SharedFolderName = "shared";
    private const string BrowserFolderName = "lunima-shared";
    private const string FileName = "Shared design.lun";
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Writes <paramref name="designJson"/>; returns its path, or <c>null</c> with <paramref name="error"/> set.</summary>
    public static string? TryWrite(string designJson, out string? error) => TryWrite(DefaultRoot(), designJson, out error);

    /// <summary>As <see cref="TryWrite(string, out string?)"/>, below <paramref name="root"/> (tests).</summary>
    public static string? TryWrite(string root, string designJson, out string? error)
    {
        try
        {
            CreateOwnerOnly(root);
            RemoveStale(root);
            var folder = Path.Combine(root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            CreateOwnerOnly(folder);
            var path = Path.Combine(folder, FileName);
            using (var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
                writer.Write(designJson);
            error = null;
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return null;
        }
    }

    private static string DefaultRoot() => OperatingSystem.IsBrowser()
        ? Path.Combine(Path.GetTempPath(), BrowserFolderName)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName, SharedFolderName);

    private static void CreateOwnerOnly(string folder)
    {
        Directory.CreateDirectory(folder);
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsBrowser())
            File.SetUnixFileMode(folder, OwnerOnly);
    }

    private static void RemoveStale(string root)
    {
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder) < KeepFor)
                continue;
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still open elsewhere; the next handoff tries again.
            }
        }
    }
}
