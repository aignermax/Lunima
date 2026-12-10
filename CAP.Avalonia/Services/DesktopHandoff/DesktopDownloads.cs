using CAP_Core.Update;

namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>A Lunima Desktop installer for one platform.</summary>
/// <param name="PlatformKey">Localization key naming the platform ("Windows", "Mac (Apple silicon)").</param>
/// <param name="FileKind">The file type shown with it, e.g. <c>.msi</c>.</param>
/// <param name="Url">The direct download address.</param>
/// <param name="Version">The release, e.g. <c>v0.22.0</c>.</param>
/// <param name="SizeBytes">The file size.</param>
public sealed record DesktopDownload(string PlatformKey, string FileKind, string Url, string Version, long SizeBytes);

/// <summary>
/// Picks the installer for the visitor's platform from the latest release, the same files the
/// landing page offers (<c>docs/index.html</c>): the MSI on Windows, the Apple-silicon DMG on a
/// Mac (Intel Macs take "Other platforms"), the tarball on Linux.
/// </summary>
public static class DesktopDownloads
{
    /// <summary>The release page listing every download; the fallback when nothing better is known.</summary>
    public const string ReleasesPage = "https://github.com/aignermax/Lunima/releases/latest";

    private static readonly IReadOnlyDictionary<ClientPlatform, (string Suffix, string PlatformKey, string FileKind)> Preferred =
        new Dictionary<ClientPlatform, (string, string, string)>
        {
            [ClientPlatform.Windows] = (".msi", "OpenInDesktop.Platform.Windows", ".msi"),
            [ClientPlatform.MacOS] = ("-osx-arm64.dmg", "OpenInDesktop.Platform.MacAppleSilicon", ".dmg"),
            [ClientPlatform.Linux] = ("-linux-x64.tar.gz", "OpenInDesktop.Platform.Linux", ".tar.gz"),
        };

    /// <summary>The installer for <paramref name="platform"/> in <paramref name="release"/>; <c>null</c> when there is none.</summary>
    public static DesktopDownload? For(ClientPlatform platform, GitHubReleaseInfo? release)
    {
        if (release == null || !Preferred.TryGetValue(platform, out var preferred))
            return null;
        var asset = release.Assets.FirstOrDefault(a =>
            a.Name.EndsWith(preferred.Suffix, StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(a.BrowserDownloadUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps);
        return asset == null
            ? null
            : new DesktopDownload(preferred.PlatformKey, preferred.FileKind, asset.BrowserDownloadUrl, release.TagName, asset.Size);
    }
}
