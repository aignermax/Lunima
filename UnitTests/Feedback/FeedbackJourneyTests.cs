using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.Services.Localization;
using Shouldly;

namespace UnitTests.Feedback;

[Collection("LocalizationSingleton")]
public sealed class FeedbackJourneyTests
{
    [AvaloniaFact]
    public async Task DesktopDialogFocusesInputAndEscapeClosesWithoutLaunching()
    {
        using var f = new FeedbackJourneyFixture();
        var host = new CAP.Avalonia.Views.Shell.Hosting.ShellDialogHost
        { Presenter = new CAP.Avalonia.Views.Shell.Hosting.WindowDialogPresenter(f.Window) };
        var model = new CAP.Avalonia.ViewModels.Feedback.FeedbackViewModel(
            new GitHubFeedbackTransport(f.Launcher), new FeedbackDialogService(host));
        var open = model.OpenCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var dialog = f.Window.OwnedWindows.Single(window => window.Content is CAP.Avalonia.Views.Feedback.FeedbackDialog);
        try
        {
            dialog.FocusManager!.GetFocusedElement().ShouldBeOfType<TextBox>();
            dialog.KeyTextInput("Desktop report");
            model.ReportText.ShouldBe("Desktop report");
            dialog.KeyPress(Key.Escape, RawInputModifiers.None);
            f.Window.KeyRelease(Key.Escape, RawInputModifiers.None);
            await open;
            f.Launcher.Calls.ShouldBeEmpty();
            model.ReportText.ShouldBe("Desktop report");
        }
        finally { dialog.Close(); }
    }

    [AvaloniaFact]
    public async Task ToolbarTypePreviewCancelThenOpenDraftPreservesDesignAndUsesReviewedPayloadOnce()
    {
        using var f = new FeedbackJourneyFixture();
        var before = Snapshot(f);
        var editor = f.Toolbar.FindControl<Button>("FeedbackButton")!;
        editor.Focus().ShouldBeTrue();
        Dispatcher.UIThread.RunJobs();
        var open = f.Open();
        await f.Feedback.OpenCommand.ExecuteAsync(null);
        f.Presenter.OpenFrames.Count().ShouldBe(1);
        f.Type("Route failed: α & β + #?\nExpected a bend.");
        f.Preview();
        f.Feedback.DraftBody.ShouldContain("Lunima:");
        f.Feedback.DraftBody.ShouldContain("OS:");
        f.Feedback.DraftBody.ShouldNotContain("Preserved design");
        f.Dialog.FindControl<Button>("CancelButton")!.Command!.Execute(null);
        await open;
        f.Launcher.Calls.ShouldBeEmpty();
        f.Window.FocusManager!.GetFocusedElement().ShouldBeSameAs(editor);

        open = f.Open();
        f.Feedback.ReportText.ShouldContain("Route failed");
        f.Dialog.FindControl<TextBox>("DraftTitleInput")!.Text = "Bug & idea #1 + 日本語";
        f.Dialog.FindControl<TextBox>("DraftBodyInput")!.Text = "Only this edited payload: α & β\n#? +";
        Dispatcher.UIThread.RunJobs();
        var title = f.Feedback.DraftTitle;
        var body = f.Feedback.DraftBody;
        var send = f.Dialog.FindControl<Button>("OpenDraftButton")!;
        send.Command!.Execute(null);
        send.Command.Execute(null);
        f.Launcher.Calls.ShouldBe(new[] { GitHubFeedbackTransport.DraftUrl
            + "?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body) });
        f.Feedback.Status.ShouldBe(LocalizationService.Instance.Translate("Feedback.Opened"));
        Snapshot(f).ShouldBe(before);
        f.Feedback.CancelCommand.Execute(null);
        await open;
    }

    [AvaloniaFact]
    public async Task FailureRetainsCopyableDraftAndAllowsRetryWithoutChangingText()
    {
        using var f = new FeedbackJourneyFixture();
        var open = f.Open();
        f.Type("A route failed & I need help.");
        f.Feedback.IncludeEnvironment = false;
        f.Feedback.CategoryIndex = 1;
        f.Preview();
        f.Feedback.DraftTitle.ShouldBe("Lunima — Idea");
        f.Feedback.DraftBody.ShouldBe(f.Feedback.ReportText);
        var copy = f.Feedback.CopyableDraft;
        f.Launcher.Fail = true;
        f.Feedback.OpenDraftCommand.Execute(null);
        f.Feedback.Status.ShouldBe(LocalizationService.Instance.Translate("Feedback.Failed"));
        f.Feedback.CopyableDraft.ShouldBe(copy);
        f.Feedback.OpenDraftCommand.CanExecute(null).ShouldBeTrue();
        f.Feedback.DraftOpened.ShouldBeFalse();
        f.Dialog.FindControl<Button>("CopyDraftButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        (await f.Window.Clipboard!.TryGetTextAsync()).ShouldBe(copy);
        f.Feedback.Status.ShouldBe(LocalizationService.Instance.Translate("Feedback.Copied"));
        f.Launcher.Fail = false;
        f.Feedback.OpenDraftCommand.Execute(null);
        f.Launcher.Calls.Count.ShouldBe(2);
        f.Feedback.CopyableDraft.ShouldBe(copy);
        f.Feedback.CancelCommand.Execute(null);
        await open;
    }

    [AvaloniaFact]
    public async Task OversizeDraftIsNeverTruncatedOrSentAndEmptyDraftRequiresExplicitAction()
    {
        using var f = new FeedbackJourneyFixture();
        var open = f.Open();
        f.Feedback.ReportText = string.Concat(Enumerable.Repeat("路由 & ", 2000));
        f.Preview();
        f.Feedback.IsTooLong.ShouldBeTrue();
        f.Feedback.OpenDraftCommand.CanExecute(null).ShouldBeFalse();
        f.Feedback.OpenDraftCommand.Execute(null);
        f.Launcher.Calls.ShouldBeEmpty();
        f.Feedback.CopyableDraft.ShouldContain(f.Feedback.ReportText);
        f.Feedback.OpenEmptyDraftCommand.Execute(null);
        f.Feedback.OpenEmptyDraftCommand.Execute(null);
        f.Launcher.Calls.ShouldBe(new[] { GitHubFeedbackTransport.DraftUrl });
        f.Feedback.CopyableDraft.ShouldContain(f.Feedback.ReportText);
        f.Feedback.CancelCommand.Execute(null);
        await open;
    }

    [AvaloniaFact]
    public async Task EscapeCancelsAndTypingOrEnterNeverLaunchesBrowser()
    {
        using var f = new FeedbackJourneyFixture();
        var open = f.Open();
        f.Feedback.OpenDraftCommand.Execute(null);
        f.Launcher.Calls.ShouldBeEmpty();
        f.Type("Praise: the design stays open.");
        f.Window.KeyPress(Key.Enter, RawInputModifiers.None);
        f.Window.KeyRelease(Key.Enter, RawInputModifiers.None);
        f.Launcher.Calls.ShouldBeEmpty();
        f.Window.KeyPress(Key.Escape, RawInputModifiers.None);
        f.Window.KeyRelease(Key.Escape, RawInputModifiers.None);
        await open;
        f.Presenter.OpenFrames.ShouldBeEmpty();
        f.Launcher.Calls.ShouldBeEmpty();
    }
    private static string Snapshot(FeedbackJourneyFixture f)
    {
        var snapshot = System.Text.Json.JsonSerializer.SerializeToNode(f.Main.FileOperations.CaptureDesign())!;
        // Capturing a save payload stamps the capture time, independently of any document edit.
        snapshot["Metadata"]?["Authorship"]?.AsObject().Remove("Modified");
        return snapshot.ToJsonString();
    }

}
