using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.ViewModels;

/// <summary>The web app's draft hands files over as downloads; the texts say so instead of naming a folder.</summary>
[Collection("LocalizationSingleton")]
public class FeedbackOutcomeTests
{
    private static readonly FeedbackPayload Payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Guid.NewGuid(),
        FeedbackCategory.Bug, "x", Screenshot: new FeedbackAttachment("screenshot.png", "image/png", [1])));

    [Fact]
    public void DownloadedDraft_AsksToAddTheDownloads_AndShowsNoFolderButton()
    {
        var outcome = new FeedbackOutcome(new FeedbackSendResult(FeedbackSendStatus.DraftOpened, "https://github.com/x",
            ManualAttachments: Payload.Attachments, OfferedAsDownloads: true), viaRelay: false);

        outcome.HasFolder.ShouldBeFalse();
        outcome.Message.ShouldContain(string.Format(LocalizationService.Instance.Translate("Feedback.DraftAddDownloads"), "screenshot.png"));
        outcome.Message.ShouldNotContain("folder");
    }

    [Fact]
    public void WebAppPreview_ExplainsDownloads_DesktopExplainsTheFolder()
    {
        var failures = new Dictionary<FeedbackPart, string>();

        new FeedbackPreview(Payload, failures, usesRelay: false, draftOffersDownloads: true).DraftNote
            .ShouldBe(LocalizationService.Instance.Translate("Feedback.DraftNoteDownloads"));
        new FeedbackPreview(Payload, failures, usesRelay: false).DraftNote
            .ShouldBe(LocalizationService.Instance.Translate("Feedback.DraftNoteAttachments"));
    }
}
