using CAP_Core.Feedback;
using CAP.Avalonia.ViewModels.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.ViewModels;

/// <summary>The panel's flow: compose → preview → explicit send → outcome, never sending twice.</summary>
[Collection("LocalizationSingleton")]
public class FeedbackViewModelTests
{
    private static async Task<FeedbackTestKit> Previewed(bool withRelay = true, string text = "Route stays red")
    {
        var kit = new FeedbackTestKit(withRelay: withRelay);
        kit.ViewModel.Open();
        kit.ViewModel.ReportText = text;
        await kit.ViewModel.ShowPreviewCommand.ExecuteAsync(null);
        return kit;
    }

    [Fact]
    public async Task Preview_ShowsExactlyWhatWillBeSent_AndSendsNothing()
    {
        var kit = await Previewed();

        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Preview);
        var preview = kit.ViewModel.Preview.ShouldNotBeNull();
        preview.Title.ShouldBe("[Bug] Route stays red");
        preview.Body.ShouldBe(preview.Payload.Body);
        preview.Labels.ShouldBe("user-feedback, bug");
        kit.RelayTransport.Sent.ShouldBeEmpty();
        kit.DraftTransport.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Send_GoesThroughTheRelayOnce_AndShowsTheIssueLink()
    {
        var kit = await Previewed();

        await kit.ViewModel.SendCommand.ExecuteAsync(null);
        await kit.ViewModel.SendCommand.ExecuteAsync(null);

        kit.RelayTransport.Sent.Count.ShouldBe(1, "a filed report is never sent again");
        kit.RelayTransport.Sent[0].ShouldBeSameAs(kit.ViewModel.Preview!.Payload);
        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Result);
        var outcome = kit.ViewModel.Outcome.ShouldNotBeNull();
        outcome.IsCreated.ShouldBeTrue();
        outcome.Message.ShouldContain("#4242");
        kit.ViewModel.OpenIssueCommand.Execute(null);
        kit.Urls.Urls.ShouldBe(["https://github.com/aignermax/Lunima/issues/4242"]);
    }

    [Fact]
    public async Task WithoutARelay_SendOpensTheDraft()
    {
        var kit = await Previewed(withRelay: false);
        kit.ViewModel.Preview!.UsesRelay.ShouldBeFalse();

        await kit.ViewModel.SendCommand.ExecuteAsync(null);

        kit.DraftTransport.Sent.Count.ShouldBe(1);
        kit.ViewModel.Outcome!.IsDraft.ShouldBeTrue();
    }

    [Fact]
    public async Task FailedRelay_CanRetryWithTheSameReportId_OrFallBackToADraft()
    {
        var kit = await Previewed();
        kit.RelayTransport.Result = FeedbackSendResult.Failed(FeedbackFailure.Network, "offline");

        await kit.ViewModel.SendCommand.ExecuteAsync(null);
        kit.ViewModel.Outcome!.IsFailed.ShouldBeTrue();
        kit.ViewModel.Outcome.CanFallBackToDraft.ShouldBeTrue();
        await kit.ViewModel.SendCommand.ExecuteAsync(null);
        kit.RelayTransport.Sent.Select(p => p.ReportId).Distinct().Count().ShouldBe(1, "retries are idempotent on the relay");

        await kit.ViewModel.SendAsDraftCommand.ExecuteAsync(null);
        kit.DraftTransport.Sent.Count.ShouldBe(1);
        kit.ViewModel.Outcome!.IsDraft.ShouldBeTrue();
    }

    [Fact]
    public async Task Timeout_OffersRetryOnly_NeverADraftThatCouldDuplicate()
    {
        var kit = await Previewed();
        kit.RelayTransport.Result = FeedbackSendResult.Failed(FeedbackFailure.Timeout, "slow");

        await kit.ViewModel.SendCommand.ExecuteAsync(null);

        kit.ViewModel.Outcome!.CanRetry.ShouldBeTrue();
        kit.ViewModel.Outcome.CanFallBackToDraft.ShouldBeFalse("the relay may already have filed it");
        kit.ViewModel.Outcome.Message.ShouldContain("may already have been filed");
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void EditingWhileThePreviewIsAssembled_LocksTheInputs_AndDropsTheStaleResult()
    {
        var kit = new FeedbackTestKit();
        kit.ViewModel.ReportText = "first";
        kit.ViewModel.IncludeScreenshot = true;

        var assembling = kit.ViewModel.ShowPreviewCommand.ExecuteAsync(null);
        kit.ViewModel.IsIdle.ShouldBeFalse("the compose inputs are disabled while attachments are captured");
        kit.ViewModel.ReportText = "changed meanwhile";
        while (!assembling.IsCompleted)
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Compose, "a preview of the old text must not appear");
        kit.ViewModel.Preview.ShouldBeNull();
        kit.ViewModel.IsIdle.ShouldBeTrue();
    }

    [Fact]
    public async Task EditingAfterPreview_GoesBackToCompose_WithANewReportId()
    {
        var kit = await Previewed();
        var firstId = kit.ViewModel.Preview!.Payload.ReportId;

        kit.ViewModel.IncludeDiagnostics = true;

        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Compose);
        kit.ViewModel.Preview.ShouldBeNull();
        await kit.ViewModel.ShowPreviewCommand.ExecuteAsync(null);
        kit.ViewModel.Preview!.Payload.ReportId.ShouldNotBe(firstId);
        kit.ViewModel.Preview.Body.ShouldContain("**Diagnostics**");
    }

    [Fact]
    public void EmptyText_CannotBePreviewed()
    {
        var kit = new FeedbackTestKit();
        kit.ViewModel.ShowPreviewCommand.CanExecute(null).ShouldBeFalse();
        kit.ViewModel.ReportText = "   ";
        kit.ViewModel.ShowPreviewCommand.CanExecute(null).ShouldBeFalse();
        kit.ViewModel.ReportText = "ok";
        kit.ViewModel.ShowPreviewCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public void Draft_SurvivesCloseAndReopen()
    {
        var kit = new FeedbackTestKit();
        kit.ViewModel.Open();
        kit.ViewModel.ReportText = "half-written";
        kit.ViewModel.Category = FeedbackCategory.Idea;
        kit.ViewModel.IncludeScreenshot = true;

        kit.ViewModel.CloseCommand.Execute(null);
        kit.ViewModel.ToggleCommand.Execute(null);

        kit.ViewModel.IsOpen.ShouldBeTrue();
        kit.ViewModel.ReportText.ShouldBe("half-written");
        kit.ViewModel.IsIdea.ShouldBeTrue();
        kit.ViewModel.IncludeScreenshot.ShouldBeTrue();
    }

    [Fact]
    public async Task SendingIsAsync_Busy_AndCancellable()
    {
        var kit = await Previewed();
        kit.RelayTransport.Gate = new TaskCompletionSource();

        var sending = kit.ViewModel.SendCommand.ExecuteAsync(null);

        sending.IsCompleted.ShouldBeFalse("the UI thread is free while the report travels");
        kit.ViewModel.IsBusy.ShouldBeTrue();
        kit.ViewModel.SendCommand.CanExecute(null).ShouldBeFalse();
        kit.ViewModel.CancelWorkCommand.Execute(null);
        await sending;
        kit.ViewModel.IsBusy.ShouldBeFalse();
        kit.ViewModel.Outcome!.Result.Failure.ShouldBe(FeedbackFailure.Cancelled);
        kit.ViewModel.Outcome.CanFallBackToDraft.ShouldBeFalse();
    }

    [Fact]
    public async Task NewReport_ClearsTheText_AndStartsOver()
    {
        var kit = await Previewed();
        await kit.ViewModel.SendCommand.ExecuteAsync(null);

        kit.ViewModel.NewReportCommand.Execute(null);

        kit.ViewModel.ReportText.ShouldBeEmpty();
        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Compose);
        kit.ViewModel.Outcome.ShouldBeNull();
    }

    [Fact]
    public void Opening_ClearsTheReminderDot()
    {
        var kit = new FeedbackTestKit();
        kit.Nudge.RecordError();
        kit.Nudge.IsVisible.ShouldBeTrue();

        kit.ViewModel.Open();

        kit.Nudge.IsVisible.ShouldBeFalse();
    }
}
