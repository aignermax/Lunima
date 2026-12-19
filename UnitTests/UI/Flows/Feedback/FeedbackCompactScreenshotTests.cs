using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows.Feedback;

/// <summary>Exercises the phone-width feedback journey in the current browser shell.</summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class FeedbackCompactScreenshotTests
{
    private const int PhoneWidth = 390;
    private const int PhoneHeight = 860;
    private const string Draft = "Route stays red after moving the splitter.";

    /// <summary>Entry, review, dismissal and draft delivery keep the open design intact.</summary>
    [AvaloniaFact]
    public async Task PhoneJourney_ControlsDoNotOverlap_AndDraftAndDesignSurvive()
    {
        using var flow = new FeedbackFlowFixture(withRelay: false, PhoneWidth, PhoneHeight);
        flow.Host.Vm.CompactLayout.IsBrowserHost = true;
        await DesignTextPaneFlow.LoadMziAsync(flow.Host.Vm);
        flow.Host.Vm.Home.OnProjectOpened();
        ScreenshotArtifacts.SettleAnimations();
        flow.Host.Vm.CompactLayout.IsCompact.ShouldBeTrue();
        var designBefore = DesignContent(flow);
        var frames = new List<object>();

        AssertReachable(flow, flow.ToolbarButton);
        AutomationProperties.GetName(flow.ToolbarButton).ShouldBe("Feedback");
        AssertStatusDoesNotOverlap(flow);
        Capture(flow, frames, "01-390-entry", "Feedback is reachable above the preserved design at 390 px.");

        flow.OpenAndType(Draft);
        flow.Click("AttachDiagnosticsBox");
        flow.Kit.ViewModel.IncludeDiagnostics.ShouldBeTrue();
        AssertReachable(flow, flow.Named<Button>("FeedbackCloseButton"));
        AssertPanelOutsideStatus(flow);
        Capture(flow, frames, "02-390-open", "The separate feedback overlay retains the report and explicit attachment choices.");
        ScrollTo(flow, "FeedbackPreviewButton");

        flow.Click("FeedbackPreviewButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.IsPreviewing, "preview opens through the visible button");
        flow.Kit.ViewModel.Preview!.Payload.Attachments.ShouldBeEmpty();
        flow.Named<SelectableTextBlock>("FeedbackPreviewBody").Text!.ShouldContain(Draft);
        flow.Kit.DraftTransport.Sent.ShouldBeEmpty();
        ScrollTo(flow, "FeedbackPreviewTitle");
        ScrollTo(flow, "FeedbackSendButton");
        AssertReachable(flow, flow.Named<Button>("FeedbackBackButton"));
        AssertPanelOutsideStatus(flow);
        Capture(flow, frames, "03-390-preview", "The exact report, edit action and browser-draft action are reachable before delivery.");

        flow.Click("FeedbackCloseButton");
        flow.Kit.ViewModel.IsOpen.ShouldBeFalse();
        AssertReachable(flow, flow.ToolbarButton);
        UiInput.Click(flow.Window, flow.ToolbarButton);
        flow.Kit.ViewModel.ReportText.ShouldBe(Draft);
        flow.Kit.ViewModel.IncludeDiagnostics.ShouldBeTrue();
        flow.Kit.ViewModel.IsPreviewing.ShouldBeTrue();
        ScrollTo(flow, "FeedbackSendButton");
        flow.Click("FeedbackSendButton");
        flow.PumpUntil(() => flow.Kit.ViewModel.HasOutcome, "offline draft transport returns");
        flow.Kit.DraftTransport.Sent.Count.ShouldBe(1);
        flow.Kit.RelayTransport.Sent.ShouldBeEmpty();
        flow.Kit.ViewModel.Outcome!.IsDraft.ShouldBeTrue();
        Capture(flow, frames, "04-390-draft", "The offline transport reports a browser draft, not a deployed relay issue.");
        flow.Click("FeedbackCloseButton");
        flow.Kit.ViewModel.ReportText.ShouldBe(Draft);
        DesignContent(flow).ShouldBe(designBefore);
        Capture(flow, frames, "05-390-restored", "Closing feedback restores the unchanged design and keeps the report text.");

        var status = flow.Named<ScrollViewer>("StatusBarViewport");
        var initialOffset = status.Offset.X;
        flow.Window.MouseWheel(UiInput.PointIn(flow.Window, status), new Vector(-20, 0));
        UiInput.RunJobs();
        status.Offset.X.ShouldBeGreaterThan(initialOffset, "the compact status strip scrolls horizontally");
        AssertReachable(flow, flow.Named<Border>("ActiveProcessIndicator"));
        AssertStatusDoesNotOverlap(flow);
        Capture(flow, frames, "06-390-status-scrolled", "Horizontal scrolling reveals the process status without overlapping other fields.");
        WriteManifest(frames);
    }

    /// <summary>Desktop widths keep the fixed status strip and its non-overlapping fields.</summary>
    [AvaloniaTheory]
    [InlineData(1024)]
    [InlineData(1440)]
    public void DesktopStatus_RemainsFixed(int width)
    {
        using var flow = new FeedbackFlowFixture(width: width);
        var status = flow.Named<ScrollViewer>("StatusBarViewport");
        status.HorizontalScrollBarVisibility.ShouldBe(global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        status.Parent.ShouldBeOfType<Border>().Bounds.Height.ShouldBe(26);
        AssertStatusDoesNotOverlap(flow);
    }

    private static string DesignContent(FeedbackFlowFixture flow)
    {
        var design = flow.Host.Vm.FileOperations.CaptureDesign();
        // CaptureDesign stamps the export time even when the editor has not changed.
        design.Metadata!.Authorship!.Modified = "";
        return JsonSerializer.Serialize(design);
    }

    private static void AssertStatusDoesNotOverlap(FeedbackFlowFixture flow)
    {
        var fields = flow.Named<DockPanel>("StatusBarRoot").Children
            .Where(control => control.IsVisible && control.Bounds.Width > 0).ToArray();
        for (var i = 0; i < fields.Length; i++)
        for (var j = i + 1; j < fields.Length; j++)
            fields[i].Bounds.Intersects(fields[j].Bounds).ShouldBeFalse(
                $"status fields {fields[i].Name ?? fields[i].GetType().Name} and {fields[j].Name ?? fields[j].GetType().Name} must not overlap");
    }

    private static void AssertPanelOutsideStatus(FeedbackFlowFixture flow)
    {
        var panel = BoundsInWindow(flow, flow.Named<Border>("FeedbackPanelCard"));
        var status = BoundsInWindow(flow, flow.Named<ScrollViewer>("StatusBarViewport"));
        panel.Bottom.ShouldBeLessThanOrEqualTo(status.Top);
        panel.Left.ShouldBeGreaterThanOrEqualTo(0);
        panel.Right.ShouldBeLessThanOrEqualTo(PhoneWidth);
    }

    private static void ScrollTo(FeedbackFlowFixture flow, string name)
    {
        var control = flow.Named<Control>(name);
        control.BringIntoView();
        UiInput.RunJobs();
        AssertReachable(flow, control);
    }

    private static void AssertReachable(FeedbackFlowFixture flow, Control control)
    {
        control.IsEffectivelyVisible.ShouldBeTrue();
        control.IsEffectivelyEnabled.ShouldBeTrue();
        var bounds = BoundsInWindow(flow, control);
        new Rect(flow.Window.Bounds.Size).Contains(bounds).ShouldBeTrue($"{control.Name} fits inside the viewport");
        var hit = flow.Window.InputHitTest(bounds.Center) as Visual;
        (hit == control || hit?.GetVisualAncestors().Contains(control) == true).ShouldBeTrue(
            $"{control.Name} at {bounds} is reachable; hit {hit?.GetType().Name}");
    }

    private static Rect BoundsInWindow(FeedbackFlowFixture flow, Control control) =>
        new(control.TranslatePoint(default, flow.Window)!.Value, control.Bounds.Size);

    private static void Capture(FeedbackFlowFixture flow, List<object> frames, string name, string caption)
    {
        ScreenshotArtifacts.SettleAnimations();
        using var frame = flow.Window.CaptureRenderedFrame().ShouldNotBeNull();
        frame.PixelSize.ShouldBe(new PixelSize(PhoneWidth, PhoneHeight));
        var directory = OutputDirectory();
        Directory.CreateDirectory(directory);
        ScreenshotArtifacts.SavePng(frame, Path.Combine(directory, name + ".png"));
        frames.Add(new { file = name + ".png", caption });
    }

    private static void WriteManifest(List<object> frames) => File.WriteAllText(
        Path.Combine(OutputDirectory(), "manifest.json"),
        JsonSerializer.Serialize(frames, new JsonSerializerOptions { WriteIndented = true }));

    private static string OutputDirectory() => Environment.GetEnvironmentVariable("UI_SHOT_DIR")
        ?? Path.Combine(Path.GetTempPath(), "cap-pr-media", "issue-1809-compact");
}
