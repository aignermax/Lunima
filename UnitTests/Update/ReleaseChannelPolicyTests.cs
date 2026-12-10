using CAP_Core.Update;
using Shouldly;

namespace UnitTests.Update;

public class ReleaseChannelPolicyTests
{
    private static GitHubReleaseInfo Release(string tag, bool prerelease = false, bool signed = true) =>
        new()
        {
            TagName = tag,
            IsPrerelease = prerelease,
            Assets = signed
                ? [new GitHubReleaseAsset { Name = ReleaseChannelPolicy.ManifestAssetName }]
                : [],
        };

    [Fact]
    public void PreviewWithoutManifest_IsSkipped_AndDoesNotShadowAnOlderSignedPreview()
    {
        var unsigned = Release("v0.25.0-dev.12", prerelease: true, signed: false);
        var signed = Release("v0.25.0-dev.11", prerelease: true);

        ReleaseChannelPolicy.IsPreviewBuild(unsigned).ShouldBeFalse();
        ReleaseChannelPolicy.NewestPreview([unsigned, signed]).ShouldBeSameAs(signed);
        ReleaseChannelPolicy.SelectCandidate(Release("v0.24.0"), unsigned, includePrereleases: true)!
            .TagName.ShouldBe("v0.24.0");
    }

    [Fact]
    public void StableChannel_IgnoresNewerPreview()
    {
        var stable = Release("v0.24.0");
        var preview = Release("v0.25.0-dev.3", prerelease: true);

        ReleaseChannelPolicy.SelectCandidate(stable, preview, includePrereleases: false).ShouldBeSameAs(stable);
    }

    [Fact]
    public void PrereleaseChannel_OffersNewerPreview()
    {
        var stable = Release("v0.24.0");
        var preview = Release("v0.25.0-dev.3", prerelease: true);

        ReleaseChannelPolicy.SelectCandidate(stable, preview, includePrereleases: true).ShouldBeSameAs(preview);
    }

    [Fact]
    public void PrereleaseChannel_OffersStable_OnceItOutranksThePreview()
    {
        var stable = Release("v0.25.0");
        var preview = Release("v0.25.0-dev.9", prerelease: true);

        ReleaseChannelPolicy.SelectCandidate(stable, preview, includePrereleases: true).ShouldBeSameAs(stable);
    }

    [Fact]
    public void PrereleaseChannel_WithoutStable_OffersPreview()
    {
        var preview = Release("v0.25.0-dev.1", prerelease: true);

        ReleaseChannelPolicy.SelectCandidate(null, preview, includePrereleases: true).ShouldBeSameAs(preview);
    }

    [Fact]
    public void StableChannel_NeverReturnsAPrereleaseEvenIfOneArrivesAsLatest()
    {
        var mislabelled = Release("v0.25.0-dev.1", prerelease: true);

        ReleaseChannelPolicy.SelectCandidate(mislabelled, null, includePrereleases: false).ShouldBeNull();
    }

    [Theory]
    [InlineData("v0.24.0-build.17", true)]  // old manual build: no publisher manifest
    [InlineData("v0.25.0-dev.3", false)]    // preview tag, but not marked prerelease on GitHub
    [InlineData("v0.25.0-rc.1", true)]
    [InlineData("vendor-cache-nazca-0.6.1", true)]
    public void OnlyPrereleasesTaggedDevN_ArePreviewBuilds(string tag, bool prerelease)
    {
        var release = Release(tag, prerelease);

        ReleaseChannelPolicy.IsPreviewBuild(release).ShouldBeFalse();
        ReleaseChannelPolicy.SelectCandidate(Release("v0.24.0"), release, includePrereleases: true)!
            .TagName.ShouldBe("v0.24.0");
    }

    [Fact]
    public void NewestPreview_PicksHighestDevBuild_IgnoringOtherReleases()
    {
        var releases = new[]
        {
            Release("v0.25.0-dev.9", prerelease: true),
            Release("v0.25.0-dev.10", prerelease: true),
            Release("v0.24.0"),
            Release("v0.24.0-build.50", prerelease: true),
            Release("v0.24.0-dev.80", prerelease: true),
        };

        ReleaseChannelPolicy.NewestPreview(releases)!.TagName.ShouldBe("v0.25.0-dev.10");
    }

    [Fact]
    public void LeavingThePreviewChannel_DoesNotOfferALowerStable()
    {
        // Installed 0.25.0-dev.4; stable channel sees only 0.24.0, which is not newer.
        var installed = SemanticVersion.Parse("0.25.0-dev.4");
        var offered = ReleaseChannelPolicy.SelectCandidate(Release("v0.24.0"), null, includePrereleases: false)!;

        ReleaseAssetPolicy.IsNewerThan(offered, installed).ShouldBeFalse();
        ReleaseAssetPolicy.IsNewerThan(Release("v0.25.0"), installed).ShouldBeTrue();
    }
}
