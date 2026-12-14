using Avalonia;
using UnitTests.UI;
using UnitTests.UI.Flows;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.ResponsiveToolbar;
using CAP.Avalonia.Services.Localization;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.Feedback;

[Collection("LocalizationSingleton")]
public sealed class FeedbackLayoutTests
{
    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    public async Task FeedbackIsReachableWithinTwoClicksAndLocalizedDialogFits(string locale)
    {
        var oldLanguage = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage(locale);
        try
        {
            foreach (var width in new[] { 1440, 800, 390 })
            {
                using var f = new FeedbackJourneyFixture(width, compact: width == 390);
                var button = RevealFeedback(f);
                button.IsEffectivelyVisible.ShouldBeTrue();
                button.Bounds.Width.ShouldBeGreaterThan(0);
                button.Content.ShouldBe(LocalizationService.Instance.Translate("Feedback.Title"));
                if (width == 390)
                {
                    var point = button.TranslatePoint(default, f.Window)!.Value;
                    point.X.ShouldBeGreaterThanOrEqualTo(0);
                    (point.X + button.Bounds.Width).ShouldBeLessThanOrEqualTo(width);
                }
                Capture(f, locale, width, "entry");
                button.Focus().ShouldBeTrue();
                UiInput.PressKey(f.Window, Key.Enter);
                var open = f.Feedback.OpenCommand.ExecutionTask!;
                open.ShouldNotBeNull();
                f.Window.FocusManager!.GetFocusedElement().ShouldBeSameAs(f.Dialog.InitialInput);
                f.Type("Route failed between two ports. Expected a smooth bend; the connection remained red.");
                Capture(f, locale, width, "dialog");
                f.Preview();
                f.Window.FocusManager!.GetFocusedElement().ShouldBeSameAs(
                    f.Dialog.FindControl<TextBox>("DraftBodyInput"));
                AssertContentFits(f);
                f.Launcher.Fail = true;
                f.Feedback.OpenDraftCommand.Execute(null);
                Capture(f, locale, width, "error");
                f.Dialog.FindControl<TextBox>("DraftBodyInput")!.Text.ShouldBe(f.Feedback.DraftBody);
                f.Feedback.CancelCommand.Execute(null);
                await open;
                Dispatcher.UIThread.RunJobs();
                button.IsFocused.ShouldBeTrue();
                f.Main.Canvas.Components.Single().Component.Identifier.ShouldBe("Preserved design");
            }
        }
        finally { LocalizationService.Instance.SetLanguage(oldLanguage); }
    }

    private static Button RevealFeedback(FeedbackJourneyFixture f)
    {
        if (f.Main.CompactLayout.IsCompact)
            return f.Toolbar.FindControl<Button>("CompactFeedbackButton")!;
        var panel = f.Toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
        var groups = panel.Children.OfType<ToolbarGroup>().ToArray();
        var group = f.Toolbar.FindControl<ToolbarGroup>("FeedbackToolbarGroup")!;
        if (panel.OverflowGroups.Contains(Array.IndexOf(groups, group)))
        {
            var more = f.Toolbar.FindControl<Button>("MoreToolsButton")!;
            more.Flyout!.ShowAt(more);
            Dispatcher.UIThread.RunJobs();
            more.Flyout.IsOpen.ShouldBeTrue();
            group.OverflowContent.ShouldNotBeNull();
        }
        var files = f.Toolbar.FindControl<ToolbarGroup>("FileToolbarGroup")!;
        files.Bounds.Left.ShouldBeGreaterThanOrEqualTo(0);
        files.IsHitTestVisible.ShouldBeTrue();
        return f.Toolbar.FindControl<Button>("FeedbackButton")!;
    }

    private static void AssertContentFits(FeedbackJourneyFixture f)
    {
        foreach (var control in f.Dialog.GetVisualDescendants().OfType<Control>()
                     .Where(c => c is Button or TextBox && c.IsEffectivelyVisible))
        {
            var position = control.TranslatePoint(default, f.Dialog)!.Value;
            position.X.ShouldBeGreaterThanOrEqualTo(0);
            (position.X + control.Bounds.Width).ShouldBeLessThanOrEqualTo(f.Dialog.Bounds.Width + 1);
        }
    }

    private static void Capture(FeedbackJourneyFixture f, string locale, int width, string state)
    {
        var output = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (output == null || locale != "de") return;
        Directory.CreateDirectory(output);
        ScreenshotArtifacts.SettleAnimations();
        using var bitmap = f.Window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(output, $"{width}-{state}.png"));
    }
}
