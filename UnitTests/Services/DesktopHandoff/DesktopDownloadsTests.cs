using CAP.Avalonia.Services.DesktopHandoff;
using CAP_Core.Update;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopHandoff;

/// <summary>The installer offered per platform matches the files a release publishes.</summary>
public class DesktopDownloadsTests
{
    internal static GitHubReleaseInfo Release() => new()
    {
        TagName = "v0.22.0",
        Assets =
        [
            Asset("Lunima-0.22.0-win-x64.zip", 90),
            Asset("Lunima-Setup-0.22.0.msi", 84),
            Asset("Lunima-0.22.0-linux-x64.tar.gz", 88),
            Asset("Lunima-0.22.0-osx-x64.dmg", 95),
            Asset("Lunima-0.22.0-osx-arm64.dmg", 92),
            Asset("release-manifest.json", 0),
        ],
    };

    private static GitHubReleaseAsset Asset(string name, int megabytes) => new()
    {
        Name = name,
        BrowserDownloadUrl = $"https://github.com/aignermax/Lunima/releases/download/v0.22.0/{name}",
        Size = megabytes * 1024L * 1024L,
    };

    [Theory]
    [InlineData(ClientPlatform.Windows, "Lunima-Setup-0.22.0.msi", ".msi")]
    [InlineData(ClientPlatform.MacOS, "Lunima-0.22.0-osx-arm64.dmg", ".dmg")]
    [InlineData(ClientPlatform.Linux, "Lunima-0.22.0-linux-x64.tar.gz", ".tar.gz")]
    public void EachDesktopPlatform_GetsItsInstaller(ClientPlatform platform, string file, string kind)
    {
        var download = DesktopDownloads.For(platform, Release()).ShouldNotBeNull();

        download.Url.ShouldEndWith("/" + file);
        download.FileKind.ShouldBe(kind);
        download.Version.ShouldBe("v0.22.0");
        download.SizeBytes.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void PhonesAndUnknownReleases_GetNoDirectDownload()
    {
        DesktopDownloads.For(ClientPlatform.Other, Release()).ShouldBeNull();
        DesktopDownloads.For(ClientPlatform.Windows, null).ShouldBeNull();
        DesktopDownloads.For(ClientPlatform.Windows, new GitHubReleaseInfo { TagName = "v1" }).ShouldBeNull();
    }

    [Fact]
    public void OnlyHttpsDownloadsAreOffered()
    {
        var release = new GitHubReleaseInfo
        {
            TagName = "v1",
            Assets = [new GitHubReleaseAsset { Name = "Lunima-Setup-1.msi", BrowserDownloadUrl = "http://example.com/Lunima-Setup-1.msi" }],
        };

        DesktopDownloads.For(ClientPlatform.Windows, release).ShouldBeNull();
    }
}
