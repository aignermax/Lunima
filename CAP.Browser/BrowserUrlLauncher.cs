using CAP.Avalonia.Services;

namespace CAP.Browser;

/// <summary>
/// Links open in a new tab. Files live in the page's memory, so "open" and "reveal" hand the file
/// to the user as a download instead of starting a program or a file manager.
/// </summary>
internal sealed class BrowserUrlLauncher(BrowserDownloads downloads) : IUrlLauncher
{
    private static readonly string[] AllowedSchemes = [Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeMailto];

    /// <inheritdoc />
    public void Open(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && AllowedSchemes.Contains(uri.Scheme))
            BrowserInterop.OpenUrl(uri.AbsoluteUri);
        else
            Console.Error.WriteLine($"[Lunima] Error: refused to open a non-web link: {url}");
    }

    /// <inheritdoc />
    public void OpenFileOrDirectory(string path) => downloads.OfferIfFile(path);

    /// <inheritdoc />
    public void RevealInFileManager(string path) => downloads.OfferIfFile(path);
}
