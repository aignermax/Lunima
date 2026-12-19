using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.Views.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows.Feedback;

/// <summary>
/// The feedback panel driven by real clicks and keys in the editor window: toolbar → type →
/// attachments → preview → send → issue link; Esc order; the canvas stays usable.
/// </summary>
[Collection("LocalizationSingleton")]
public class FeedbackPanelFlowTests
{
    [AvaloniaFact]
    public void FullJourney_ToolbarTypeAttachPreviewSend_ShowsTheIssueLink()
    {
        using var flow = new FeedbackFlowFixture();
        flow.Panel.IsVisible.ShouldBeFalse("closed until asked for");

        flow.OpenAndType("Route stays red after moving a component");
        flow.Click("FeedbackIdeaOption");
        flow.Click("AttachDiagnosticsBox");
        flow.Click("AttachScreenshotBox");
        flow.Kit.ViewModel.IncludeDiagnostics.ShouldBeTrue();
        flow.Kit.ViewModel.IncludeScreenshot.ShouldBeTrue();
        flow.Kit.ViewModel.IncludeDesign.ShouldBeFalse("the design is only sent when ticked separately");

        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "Preview shows what will be sent");
        flow.Named<TextBlock>("FeedbackPreviewTitle").Text.ShouldBe("[Idea] Route stays red after moving a component");
        flow.Named<SelectableTextBlock>("FeedbackPreviewBody").Text!.ShouldContain("**Diagnostics**");
        flow.Kit.ViewModel.Preview!.Payload.Attachments.Select(a => a.FileName).ShouldBe(["screenshot.png"]);
        flow.Named<Image>("FeedbackPreviewScreenshot").IsEffectivelyVisible.ShouldBeTrue("the screenshot is shown before it is sent");
        flow.Kit.RelayTransport.Sent.ShouldBeEmpty("nothing leaves before Send is clicked");

        flow.Click("FeedbackSendButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.HasOutcome, "Send delivers the report");
        flow.Kit.RelayTransport.Sent.Count.ShouldBe(1);
        flow.Named<TextBlock>("FeedbackOutcomeText").Text!.ShouldContain("#4242");
        flow.Click("FeedbackOpenIssueButton");
        flow.Kit.Urls.Urls.ShouldBe(["https://github.com/aignermax/Lunima/issues/4242"]);
    }

    [AvaloniaFact]
    public void Screenshot_DoesNotShowThePanelItself()
    {
        using var flow = new FeedbackFlowFixture();
        flow.OpenAndType("look");
        flow.Click("AttachScreenshotBox");

        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "preview");

        flow.Kit.ViewModel.Preview!.Payload.Attachments.Single().Content.Length.ShouldBeGreaterThan(1000);
        flow.Panel.IsVisible.ShouldBeTrue("the panel comes back after the capture");
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void WithoutARelay_SendOpensAPrefilledDraft()
    {
        using var flow = new FeedbackFlowFixture(withRelay: false);
        flow.OpenAndType("Export button is greyed out");
        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "preview");

        flow.Click("FeedbackSendButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.HasOutcome, "draft");

        flow.Kit.DraftTransport.Sent.Count.ShouldBe(1);
        flow.Kit.RelayTransport.Sent.ShouldBeEmpty();
        flow.Kit.ViewModel.Outcome!.IsDraft.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void EscInsideThePanel_ClosesIt_AndKeepsTheDraft()
    {
        using var flow = new FeedbackFlowFixture();
        flow.OpenAndType("half a thought");

        UiInput.PressKey(flow.Window, Key.Escape);

        flow.Kit.ViewModel.IsOpen.ShouldBeFalse();
        flow.Panel.IsVisible.ShouldBeFalse();
        flow.ToolbarButton.IsFocused.ShouldBeTrue("focus returns to the button that opened the panel");
        UiInput.Click(flow.Window, flow.ToolbarButton);
        flow.Named<TextBox>("FeedbackTextBox").Text.ShouldBe("half a thought", "the draft survives closing and reopening");
    }

    [AvaloniaFact]
    public void EscOnTheCanvas_FirstLeavesTheActiveTool_ThenClosesThePanel()
    {
        using var flow = new FeedbackFlowFixture();
        var vm = flow.Host.Vm;
        UiInput.Click(flow.Window, flow.Named<Button>("ProbeToolButton"));
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe);
        UiInput.Click(flow.Window, flow.ToolbarButton);
        UiInput.Click(flow.Window, flow.Named<Control>("CanvasArea"), 0.2, 0.5);
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue("clicking the canvas does not close the non-modal panel");

        UiInput.PressKey(flow.Window, Key.Escape);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select, "the canvas keeps its Esc first");
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue();

        UiInput.PressKey(flow.Window, Key.Escape);
        flow.Kit.ViewModel.IsOpen.ShouldBeFalse("with nothing left to cancel, Esc closes the panel");
    }

    [AvaloniaFact]
    public void HomeOverlay_KeepsItsEscFirst()
    {
        using var flow = new FeedbackFlowFixture();
        UiInput.Click(flow.Window, flow.ToolbarButton);
        flow.Host.Vm.Home.IsHomeVisible = true;
        UiInput.RunJobs();
        flow.Window.Focus();

        UiInput.PressKey(flow.Window, Key.Escape);

        flow.Host.Vm.Home.IsHomeVisible.ShouldBeFalse();
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue("one Esc closes one thing");
    }

    [AvaloniaFact]
    public void Shortcut_TogglesThePanel_AndXClosesIt()
    {
        using var flow = new FeedbackFlowFixture();

        UiInput.PressKey(flow.Window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift);
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue();
        flow.Named<TextBox>("FeedbackTextBox").IsFocused.ShouldBeTrue("the text field is ready for typing or dictation");
        UiInput.PressKey(flow.Window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift);
        flow.Kit.ViewModel.IsOpen.ShouldBeFalse();

        UiInput.Click(flow.Window, flow.ToolbarButton);
        flow.Click("FeedbackCloseButton");
        flow.Kit.ViewModel.IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void OpenPanel_SitsAtTheRightEdge_OverTheSidebar_AndLeavesTheCanvasUsable()
    {
        using var flow = new FeedbackFlowFixture();
        UiInput.Click(flow.Window, flow.ToolbarButton);
        var card = flow.Named<Border>("FeedbackPanelCard");
        var topLeft = card.TranslatePoint(new(0, 0), flow.Window)!.Value;

        (topLeft.X + card.Bounds.Width).ShouldBe(flow.Window.Bounds.Width, 1, "flush with the right edge");
        card.Bounds.Width.ShouldBeLessThan(flow.Window.Bounds.Width / 2);
        flow.Panel.GetVisualParent().ShouldBeOfType<global::Avalonia.Controls.Grid>().Name.ShouldBe("FeedbackOverlayHost",
            "an overlay above the editor, not a section inside the right sidebar");

        var componentsBefore = flow.Host.Vm.Canvas.Components.Count;
        UiInput.Click(flow.Window, flow.Named<Control>("CanvasArea"), 0.3, 0.5);
        UiInput.PressKey(flow.Window, Key.D);
        flow.Host.Vm.CanvasInteraction.CurrentMode.ShouldNotBe(InteractionMode.Select, "canvas shortcuts still work with the panel open");
        flow.Host.Vm.Canvas.Components.Count.ShouldBe(componentsBefore);
        flow.Kit.ViewModel.IsOpen.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void ErrorLogged_ShowsTheDot_ClickClearsIt()
    {
        using var flow = new FeedbackFlowFixture();
        var dot = flow.Named<Border>("NudgeDot");
        dot.IsVisible.ShouldBeFalse();

        flow.Kit.Console.LogError("Simulated failure");
        UiInput.RunJobs();

        dot.IsVisible.ShouldBeTrue("a brief cue after an error");
        flow.Kit.ViewModel.IsOpen.ShouldBeFalse("the cue never opens anything by itself");
        UiInput.Click(flow.Window, flow.ToolbarButton);
        dot.IsVisible.ShouldBeFalse();
    }
}
