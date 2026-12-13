using System.Text.RegularExpressions;

namespace CAP_Core.Update;

/// <summary>
/// Which release the updater offers on each channel. The stable channel sees only stable
/// releases; the pre-release channel offers the newer of the latest stable release and the
/// latest preview build. Neither channel ever offers a version at or below the installed one,
/// so leaving the pre-release channel waits for the next newer stable release instead of
/// forcing a downgrade.
/// </summary>
public static class ReleaseChannelPolicy
{
    private static readonly Regex PreviewTag = new(
        @"\Av(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)-dev\.(0|[1-9]\d*)\z",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Asset name of the signed publisher manifest a preview must carry.</summary>
    public const string ManifestAssetName = "release-manifest.json";

    /// <summary>
    /// True for a published preview build: a GitHub prerelease tagged <c>vX.Y.Z-dev.N</c> that
    /// carries a publisher manifest. A preview whose signing or upload failed is skipped so it
    /// cannot shadow an older, properly signed one (the signature itself is checked at download).
    /// Older manual <c>-build.N</c> prereleases carry no publisher manifest and never qualify.
    /// </summary>
    public static bool IsPreviewBuild(GitHubReleaseInfo release) =>
        release.IsPrerelease && PreviewTag.IsMatch(release.TagName)
        && release.Assets.Any(asset => asset.Name == ManifestAssetName);

    /// <summary>The newest preview build in <paramref name="releases"/>, or null.</summary>
    public static GitHubReleaseInfo? NewestPreview(IEnumerable<GitHubReleaseInfo> releases) =>
        releases.Where(IsPreviewBuild).MaxBy(release => release.ParsedVersion);

    /// <summary>
    /// The release to offer for the chosen channel. A stable candidate that is (wrongly) marked
    /// prerelease is ignored, and a preview candidate only counts on the pre-release channel.
    /// </summary>
    public static GitHubReleaseInfo? SelectCandidate(GitHubReleaseInfo? latestStable,
        GitHubReleaseInfo? latestPreview, bool includePrereleases)
    {
        var stable = latestStable is { IsPrerelease: false } && latestStable.ParsedVersion?.IsPrerelease != true
            ? latestStable : null;
        if (!includePrereleases || latestPreview == null || !IsPreviewBuild(latestPreview))
            return stable;
        if (stable?.ParsedVersion == null) return latestPreview;
        return latestPreview.ParsedVersion! > stable.ParsedVersion ? latestPreview : stable;
    }
}
