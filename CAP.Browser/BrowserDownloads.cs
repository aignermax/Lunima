using Avalonia.Threading;

namespace CAP.Browser;

/// <summary>
/// Turns files written in the page's in-memory file system into browser downloads. A tracked file
/// is offered every time it is written and has stayed unchanged for one poll, so "Save" and
/// "Save As" (and any export) reach the user's disk without changing the code that writes them.
/// </summary>
internal sealed class BrowserDownloads
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(400);
    private const string MimeType = "application/octet-stream";
    private readonly Dictionary<string, FileStamp> _offered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FileStamp> _settling = new(StringComparer.Ordinal);
    private DispatcherTimer? _timer;

    /// <summary>Offers <paramref name="path"/> as a download whenever it is written from now on.</summary>
    public void TrackWrites(string path)
    {
        _offered[path] = FileStamp.Of(path);
        _timer ??= new DispatcherTimer(PollInterval, DispatcherPriority.Background, (_, _) => Poll());
        _timer.Start();
    }

    /// <summary>Offers <paramref name="path"/> as a download now, if it is a file.</summary>
    public void OfferIfFile(string path)
    {
        if (File.Exists(path))
            Offer(path);
    }

    private void Poll()
    {
        foreach (var (path, offered) in _offered.ToList())
        {
            var current = FileStamp.Of(path);
            if (current == offered || !current.Exists)
            {
                _settling.Remove(path);
                continue;
            }
            if (_settling.TryGetValue(path, out var previous) && previous == current)
            {
                _settling.Remove(path);
                _offered[path] = current;
                Offer(path);
            }
            else
            {
                _settling[path] = current;
            }
        }
    }

    private static void Offer(string path)
    {
        try
        {
            BrowserInterop.DownloadFile(Path.GetFileName(path), MimeType, File.ReadAllBytes(path));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Lunima] Error: download of {Path.GetFileName(path)} failed: {ex.Message}");
        }
    }

    /// <summary>What identifies one version of a file.</summary>
    private readonly record struct FileStamp(bool Exists, DateTime WrittenUtc, long Length)
    {
        public static FileStamp Of(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(true, info.LastWriteTimeUtc, info.Length) : default;
        }
    }
}
