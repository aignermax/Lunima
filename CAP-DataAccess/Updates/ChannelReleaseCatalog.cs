using CAP_Core.Update;

namespace CAP_DataAccess.Updates;

/// <summary>
/// The updater's release source: honours the user's update channel on every check. The stable
/// channel asks only for the latest stable release, exactly as before; the pre-release channel
/// also looks up the newest preview build and offers whichever of the two is newer
/// (<see cref="ReleaseChannelPolicy.SelectCandidate"/>).
/// </summary>
public sealed class ChannelReleaseCatalog : IReleaseCatalog
{
    private readonly UpdateChecker _checker;
    private readonly IUpdatePreferences _preferences;

    /// <summary>Initializes a new instance of <see cref="ChannelReleaseCatalog"/>.</summary>
    public ChannelReleaseCatalog(UpdateChecker checker, IUpdatePreferences preferences)
    {
        _checker = checker;
        _preferences = preferences;
    }

    /// <summary>
    /// Returns the release to offer on the current channel, or null when nothing could be read.
    /// A failed preview lookup falls back to the stable release instead of hiding it.
    /// </summary>
    public async Task<GitHubReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        var includePrereleases = _preferences.GetReceivePrereleaseUpdates();
        var stable = await _checker.GetLatestReleaseAsync(cancellationToken).ConfigureAwait(false);
        if (!includePrereleases)
            return ReleaseChannelPolicy.SelectCandidate(stable, null, includePrereleases: false);

        var preview = await _checker.GetLatestPreviewReleaseAsync(cancellationToken).ConfigureAwait(false);
        return ReleaseChannelPolicy.SelectCandidate(stable, preview, includePrereleases: true);
    }
}
