using Avalonia.Threading;

namespace CAP.Browser;

/// <summary>
/// Keeps the preferences file (language, grid, chip size, routing …) in the browser's local
/// storage. The in-memory file system starts empty on every page load; local storage survives it.
/// </summary>
internal sealed class BrowserPreferences(string filePath)
{
    private const string StorageKey = "lunima.user-preferences";
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(2);
    private FileStamp _saved;
    private DispatcherTimer? _timer;

    /// <summary>Writes the stored preferences to the file; call before the app reads them.</summary>
    public void Restore()
    {
        if (BrowserInterop.LoadSetting(StorageKey) is not { Length: > 0 } json)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, json);
        _saved = FileStamp.Of(filePath);
    }

    /// <summary>
    /// Copies the file to local storage whenever the app has changed it, and once more when the page
    /// is hidden, so a setting changed just before a reload is not lost.
    /// </summary>
    public void KeepSaved()
    {
        _timer ??= new DispatcherTimer(SaveInterval, DispatcherPriority.Background, (_, _) => SaveIfChanged());
        _timer.Start();
        BrowserInterop.OnPageHide(SaveIfChanged);
    }

    private void SaveIfChanged()
    {
        var current = FileStamp.Of(filePath);
        if (!current.Exists || current == _saved)
            return;
        // A failed write is retried only after the next change, so a full storage logs once.
        _saved = current;
        try
        {
            BrowserInterop.SaveSetting(StorageKey, File.ReadAllText(filePath));
        }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.JavaScript.JSException)
        {
            Console.Error.WriteLine($"[Lunima] Error: preferences could not be stored: {ex.Message}");
        }
    }
}
