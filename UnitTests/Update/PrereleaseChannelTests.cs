using System.Net;
using System.Net.Http;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Update;
using CAP.Avalonia.ViewModels.Update;
using CAP_Core.Update;
using CAP_DataAccess.Updates;
using Moq;
using Shouldly;

namespace UnitTests.Update;

/// <summary>The updater's channel setting end to end: preference, GitHub lookup, offered release.</summary>
public sealed class PrereleaseChannelTests : IDisposable
{
    private readonly string _prefsPath = Path.Combine(Path.GetTempPath(), $"prerelease-channel-{Guid.NewGuid():N}.json");

    private const string LatestStableJson = """
        { "tag_name": "v99.0.0", "name": "Lunima v99.0.0", "body": "stable", "prerelease": false,
          "published_at": "2099-01-01T00:00:00Z", "assets": [] }
        """;

    private const string ReleaseListJson = """
        [
          { "tag_name": "v99.1.0-dev.7", "name": "Preview", "body": "preview 7", "prerelease": true,
            "published_at": "2099-02-02T00:00:00Z", "assets": [ { "name": "release-manifest.json", "browser_download_url": "https://example.com/m.json", "size": 1, "content_type": "application/json" } ] },
          { "tag_name": "v99.1.0-dev.12", "name": "Preview", "body": "preview 12", "prerelease": true,
            "published_at": "2099-02-03T00:00:00Z", "assets": [ { "name": "release-manifest.json", "browser_download_url": "https://example.com/m.json", "size": 1, "content_type": "application/json" } ] },
          { "tag_name": "v99.1.0-dev.13", "name": "Preview, signing failed", "body": "no manifest", "prerelease": true,
            "published_at": "2099-02-05T00:00:00Z", "assets": [] },
          { "tag_name": "v99.0.0-build.40", "name": "Manual", "body": "manual", "prerelease": true,
            "published_at": "2099-02-04T00:00:00Z", "assets": [] },
          { "tag_name": "v99.0.0", "name": "Lunima v99.0.0", "body": "stable", "prerelease": false,
            "published_at": "2099-01-01T00:00:00Z", "assets": [] },
          { "broken": true }
        ]
        """;

    public void Dispose()
    {
        if (File.Exists(_prefsPath)) File.Delete(_prefsPath);
    }

    [Fact]
    public void Preference_IsOffByDefault_AndPersists()
    {
        new UserPreferencesService(_prefsPath).GetReceivePrereleaseUpdates().ShouldBeFalse();

        new UserPreferencesService(_prefsPath).SetReceivePrereleaseUpdates(true);

        new UserPreferencesService(_prefsPath).GetReceivePrereleaseUpdates().ShouldBeTrue();
    }

    [Fact]
    public void ParseReleaseListJson_SkipsBrokenEntries()
    {
        var releases = UpdateChecker.ParseReleaseListJson(ReleaseListJson);

        releases.Count.ShouldBe(5);
        UpdateChecker.ParseReleaseListJson("{ not json").ShouldBeEmpty();
        UpdateChecker.ParseReleaseListJson("{}").ShouldBeEmpty();
    }

    [Fact]
    public async Task GetLatestPreviewReleaseAsync_ReturnsNewestSignedDevBuild()
    {
        var checker = new UpdateChecker(new HttpClient(new RoutedHandler()), "owner", "repo");

        var preview = await checker.GetLatestPreviewReleaseAsync();

        preview!.TagName.ShouldBe("v99.1.0-dev.12");
    }

    [Fact]
    public async Task StableChannel_NeverAsksForPreviews()
    {
        var handler = new RoutedHandler();
        var catalog = Catalog(handler, receivePrereleases: false);

        var offered = await catalog.GetLatestReleaseAsync();

        offered!.TagName.ShouldBe("v99.0.0");
        handler.Requests.ShouldNotContain(url => url.Contains("/releases?"));
    }

    [Fact]
    public async Task PrereleaseChannel_OffersNewestOfStableAndPreview()
    {
        var offered = await Catalog(new RoutedHandler(), receivePrereleases: true).GetLatestReleaseAsync();

        offered!.TagName.ShouldBe("v99.1.0-dev.12");
    }

    [Fact]
    public async Task PrereleaseChannel_FallsBackToStable_WhenThePreviewLookupFails()
    {
        var offered = await Catalog(new RoutedHandler(listStatus: HttpStatusCode.InternalServerError),
            receivePrereleases: true).GetLatestReleaseAsync();

        offered!.TagName.ShouldBe("v99.0.0");
    }

    [Fact]
    public async Task ViewModelToggle_SwitchesChannelForTheNextCheck_AndPersists()
    {
        var prefs = new UserPreferencesService(_prefsPath);
        var http = new HttpClient(new RoutedHandler());
        var vm = new UpdateViewModel(new ChannelReleaseCatalog(new UpdateChecker(http, "o", "r"), prefs),
            new UpdateDownloader(http), prefs, Mock.Of<IUrlLauncher>(),
            Mock.Of<IInstaller>());
        vm.ReceivePrereleaseUpdates.ShouldBeFalse();

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        vm.LatestVersionText.ShouldEndWith("v99.0.0");

        vm.ReceivePrereleaseUpdates = true;
        new UserPreferencesService(_prefsPath).GetReceivePrereleaseUpdates().ShouldBeTrue();
        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        vm.LatestVersionText.ShouldEndWith("v99.1.0-dev.12");

        vm.ReceivePrereleaseUpdates = false;
        vm.UpdateAvailable.ShouldBeFalse("leaving the channel withdraws an offered preview build");
        new UserPreferencesService(_prefsPath).GetReceivePrereleaseUpdates().ShouldBeFalse();
    }

    [Fact]
    public void ViewModel_ReadsThePersistedChannel()
    {
        new UserPreferencesService(_prefsPath).SetReceivePrereleaseUpdates(true);
        var prefs = new UserPreferencesService(_prefsPath);
        var http = new HttpClient(new RoutedHandler());

        var vm = new UpdateViewModel(new UpdateChecker(http, "o", "r"), new UpdateDownloader(http), prefs,
            Mock.Of<IUrlLauncher>(), Mock.Of<IInstaller>());

        vm.ReceivePrereleaseUpdates.ShouldBeTrue();
    }

    private ChannelReleaseCatalog Catalog(RoutedHandler handler, bool receivePrereleases)
    {
        var prefs = new UserPreferencesService(_prefsPath);
        prefs.SetReceivePrereleaseUpdates(receivePrereleases);
        return new ChannelReleaseCatalog(new UpdateChecker(new HttpClient(handler), "owner", "repo"), prefs);
    }

    /// <summary>Answers /releases/latest and /releases?… like the GitHub API.</summary>
    private sealed class RoutedHandler(HttpStatusCode listStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add(url);
            if (url.EndsWith("/releases/latest", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(LatestStableJson) });
            if (url.Contains("/releases?", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(listStatus) { Content = new StringContent(ReleaseListJson) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
