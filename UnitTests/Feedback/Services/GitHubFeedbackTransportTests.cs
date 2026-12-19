using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Services;

/// <summary>The browser fallback: opens a prefilled draft and saves what a link cannot carry.</summary>
public sealed class GitHubFeedbackTransportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lunima-feedback-tests", Guid.NewGuid().ToString("N"));
    private readonly RecordingLauncher _launcher = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static FeedbackPayload Payload(string text = "It broke", FeedbackAttachment? screenshot = null) =>
        FeedbackPayloadBuilder.Build(new FeedbackReport(Guid.NewGuid(), FeedbackCategory.Bug, text, Screenshot: screenshot));

    [Fact]
    public async Task TextOnly_OpensTheDraft_AndWritesNoFiles()
    {
        var result = await new GitHubFeedbackTransport(_launcher, _root).SendAsync(Payload(), default);

        result.Status.ShouldBe(FeedbackSendStatus.DraftOpened);
        _launcher.Urls.Single().ShouldStartWith(GitHubIssueDraftUrl.NewIssueUrl);
        result.ManualFolder.ShouldBeNull();
        _launcher.Folders.ShouldBeEmpty();
        Directory.Exists(_root).ShouldBeFalse();
    }

    [Fact]
    public async Task Attachments_AreSavedNextToTheFullReport_AndTheFolderIsOpened()
    {
        var png = new byte[] { 0x89, 0x50, 0x4e, 0x47 };
        var payload = Payload(screenshot: new FeedbackAttachment("screenshot.png", "image/png", png));

        var result = await new GitHubFeedbackTransport(_launcher, _root).SendAsync(payload, default);

        result.Status.ShouldBe(FeedbackSendStatus.DraftOpened);
        var folder = result.ManualFolder.ShouldNotBeNull();
        File.ReadAllBytes(Path.Combine(folder, "screenshot.png")).ShouldBe(png);
        File.ReadAllText(Path.Combine(folder, GitHubFeedbackTransport.ReportFileName)).ShouldContain(payload.Body);
        result.ManualAttachments!.Single().FileName.ShouldBe("screenshot.png");
        _launcher.Folders.ShouldBe([folder]);
    }

    [Fact]
    public async Task LongReport_IsShortenedInTheLink_AndKeptInFullOnDisk()
    {
        var payload = Payload(new string('x', FeedbackLimits.MaxTextCharacters));

        var result = await new GitHubFeedbackTransport(_launcher, _root).SendAsync(payload, default);

        result.BodyShortened.ShouldBeTrue();
        _launcher.Urls.Single().Length.ShouldBeLessThanOrEqualTo(GitHubIssueDraftUrl.MaxUrlLength);
        File.ReadAllText(Path.Combine(result.ManualFolder!, GitHubFeedbackTransport.ReportFileName)).ShouldContain(payload.Body);
    }

    [Fact]
    public async Task NoBrowser_FailsClearly()
    {
        _launcher.FailOpen = true;

        var result = await new GitHubFeedbackTransport(_launcher, _root).SendAsync(Payload(), default);

        result.Status.ShouldBe(FeedbackSendStatus.Failed);
        result.Failure.ShouldBe(FeedbackFailure.BrowserUnavailable);
    }

    [Fact]
    public async Task AttachmentNames_CannotEscapeTheFolder()
    {
        var payload = Payload(screenshot: new FeedbackAttachment("../../escape.png", "image/png", [1]));

        var result = await new GitHubFeedbackTransport(_launcher, _root).SendAsync(payload, default);

        File.Exists(Path.Combine(result.ManualFolder!, "escape.png")).ShouldBeTrue();
        File.Exists(Path.Combine(_root, "..", "escape.png")).ShouldBeFalse();
    }

    [Fact]
    public async Task WebApp_OffersEachFileAsADownload_AndNamesNoFolder()
    {
        var payload = Payload(screenshot: new FeedbackAttachment("screenshot.png", "image/png", [0x89, 0x50]));

        var result = await new GitHubFeedbackTransport(_launcher, _root, offerDownloads: true).SendAsync(payload, default);

        result.Status.ShouldBe(FeedbackSendStatus.DraftOpened);
        result.OfferedAsDownloads.ShouldBeTrue();
        result.ManualFolder.ShouldBeNull("a folder means nothing in the browser");
        _launcher.Folders.Select(Path.GetFileName).ShouldBe([GitHubFeedbackTransport.ReportFileName, "screenshot.png"]);
        _launcher.Folders.ShouldAllBe(file => File.Exists(file));
    }

    [Fact]
    public async Task OldBundles_AreDeleted_RecentOnesKept()
    {
        var clock = new ManualClock();
        var old = Directory.CreateDirectory(Path.Combine(_root, "old")).FullName;
        var recent = Directory.CreateDirectory(Path.Combine(_root, "recent")).FullName;
        Directory.SetLastWriteTimeUtc(old, clock.Now.UtcDateTime - GitHubFeedbackTransport.BundleLifetime - TimeSpan.FromHours(1));
        Directory.SetLastWriteTimeUtc(recent, clock.Now.UtcDateTime - TimeSpan.FromDays(1));
        var payload = Payload(screenshot: new FeedbackAttachment("screenshot.png", "image/png", [1]));

        await new GitHubFeedbackTransport(_launcher, _root, clock: clock).SendAsync(payload, default);

        Directory.Exists(old).ShouldBeFalse();
        Directory.Exists(recent).ShouldBeTrue();
    }
}
