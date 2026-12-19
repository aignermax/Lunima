using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Shouldly;
using UnitTests.UI.Flows;
using Xunit;

namespace UnitTests.UI.Flows.Feedback;

/// <summary>
/// The feedback panel's states in the app theme (Lunima ships one, dark) at a desktop and a narrow width: closed,
/// open, preview, success (relay), fallback (browser draft) and the reminder dot. Frames are
/// checked for size on every run; set CAP_UPDATE_PR_MEDIA=1 to refresh docs/pr-media/issue-1809.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class FeedbackPanelScreenshotTests
{
    private const string MediaFolder = "issue-1809";
    private const double WindowHeight = 860;

    [AvaloniaTheory]
    [InlineData(1440)]
    [InlineData(1024)]
    public async Task PanelStates_Relay(int width)
    {
        using var flow = await Start(width, withRelay: true);
        Shoot(flow, $"{width}-closed");

        flow.OpenAndType("Route stays red after I move the splitter.\nIt turns green again after undo.");
        flow.Click("AttachDiagnosticsBox");
        flow.Click("AttachScreenshotBox");
        Shoot(flow, $"{width}-open");

        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "preview");
        Shoot(flow, $"{width}-preview");

        flow.Click("FeedbackSendButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.HasOutcome, "sent");
        Shoot(flow, $"{width}-success");
    }

    [AvaloniaTheory]
    [InlineData(1440)]
    [InlineData(1024)]
    public async Task PanelStates_FallbackAndNudge(int width)
    {
        using var flow = await Start(width, withRelay: false);
        flow.Kit.Console.LogError("Simulated routing failure");
        UiInput.RunJobs();
        Shoot(flow, $"{width}-nudge");

        flow.OpenAndType("Please add a ruler tool.");
        flow.Click("FeedbackIdeaOption");
        flow.Click("AttachScreenshotBox");
        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "preview");
        flow.Kit.DraftTransport.Result = new CAP_Core.Feedback.FeedbackSendResult(CAP_Core.Feedback.FeedbackSendStatus.DraftOpened,
            CAP_Core.Feedback.GitHubIssueDraftUrl.NewIssueUrl, ManualAttachments: flow.Kit.ViewModel.Preview!.Payload.Attachments,
            ManualFolder: Path.Combine(Path.GetTempPath(), "lunima-feedback", "example"));
        flow.Click("FeedbackSendButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.HasOutcome, "draft opened");
        Shoot(flow, $"{width}-fallback");
    }

    private static async Task<FeedbackFlowFixture> Start(int width, bool withRelay)
    {
        var flow = new FeedbackFlowFixture(withRelay, width, WindowHeight);
        await DesignTextPaneFlow.LoadMziAsync(flow.Host.Vm);
        flow.Host.Vm.Home.OnProjectOpened();
        UiInput.RunJobs();
        return flow;
    }

    private static void Shoot(FeedbackFlowFixture flow, string name)
    {
        ScreenshotArtifacts.SettleAnimations();
        using var frame = flow.Window.CaptureRenderedFrame().ShouldNotBeNull();
        frame.PixelSize.Width.ShouldBeGreaterThan(900);
        var directory = ScreenshotArtifacts.ResolvePrMediaDirectory(MediaFolder);
        Directory.CreateDirectory(directory);
        ScreenshotArtifacts.SavePng(frame, Path.Combine(directory, name + ".png"));
    }
}
