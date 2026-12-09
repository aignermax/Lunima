using CAP.Avalonia.Services;

namespace CAP.Browser;

/// <summary>
/// Links open in a new tab. Files live in the page's memory, so "open" and "reveal" hand the file
/// to the user as a download instead of starting a program or a file manager.
/// </summary>
internal sealed class BrowserUrlLauncher(BrowserDownloads downloads) : IUrlLauncher
{
    /// <inheritdoc />
    public void Open(string url) => BrowserInterop.OpenUrl(url);

    /// <inheritdoc />
    public void OpenFileOrDirectory(string path) => downloads.OfferIfFile(path);

    /// <inheritdoc />
    public void RevealInFileManager(string path) => downloads.OfferIfFile(path);
}
