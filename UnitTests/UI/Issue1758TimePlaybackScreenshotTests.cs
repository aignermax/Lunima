using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FdtdRun;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using Xunit;

namespace UnitTests.UI;

/// <summary>Developer evidence on the existing field surface, with real controls and synthetic data.</summary>
[Collection("LocalizationSingleton")]
[Trait("Category", "UiScreenshots")]
public class Issue1758TimePlaybackScreenshotTests
{
    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    public async Task PlaySeekAndUnavailableInExistingViewer(string language)
    {
        var localization = LocalizationService.Instance;
        var previousLanguage = localization.ActiveLanguageCode;
        var storage = Path.Combine(Path.GetTempPath(), "tidy3d-ui-" + Guid.NewGuid().ToString("N"));
        // The results viewer hosts the field panel and the notes beneath it, as in both component windows.
        var run = FieldDialogTestFactory.Create(new FdtdFieldStore(storage)).FdtdRun;
        var vm = run.FieldView;
        var panel = new FdtdResultsViewer { DataContext = run, Margin = new(24) };
        var window = new Window { Width = 760, Height = 760, Content = panel };
        try
        {
            localization.SetLanguage(language);
            var result = Tidy3dFieldPipelineTests.Parse(Tidy3dTimePipelineTests.Fixture);
            var store = new FdtdFieldStore(storage);
            var saved = store.Save("fixture", result.Field!);
            var loaded = store.TryLoad("fixture", out var error).ShouldNotBeNull();
            error.ShouldBeNull();
            await vm.ShowAsync(loaded, FdtdFieldPowerCheck.Evaluate(loaded.PortPower, result), saved.Bytes);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var buttons = panel.GetVisualDescendants().OfType<Button>().ToList();
            var play = buttons.Single(b => b.Command == vm.TogglePlayCommand);
            Click(window, play);
            vm.IsPlaying.ShouldBeTrue();
            Click(window, play);
            var seek = panel.GetVisualDescendants().OfType<Slider>().First();
            seek.Value = 2;
            vm.FrameIndex.ShouldBe(2);
            vm.FrameText.ShouldContain("7 ps");
            vm.FrameText.ShouldContain("Hz");
            var canvas = panel.GetVisualDescendants().OfType<FdtdFieldCanvas>().Single(c => c.Field == loaded);
            canvas.Field.ShouldBeSameAs(loaded);
            canvas.Image.ShouldBeSameAs(vm.CurrentImage);
            var transform = FdtdFieldViewTransform.Fit(canvas.Field!, canvas.Bounds.Width, canvas.Bounds.Height);
            var bottomLeft = transform.ToView(0, -1);
            var topRight = transform.ToView(4, 3);
            bottomLeft.Item1.ShouldBeLessThan(topRight.Item1);
            bottomLeft.Item2.ShouldBeGreaterThan(topRight.Item2);
            canvas.Field!.Outline[0].Points[2].X.ShouldBe(4);
            FdtdFieldViewTransform.PixelIndexAt(loaded, 2d / 3, -1d / 3).ShouldBe(0);
            FdtdFieldViewTransform.PixelIndexAt(loaded, 10d / 3, 7d / 3).ShouldBe(8);
            loaded.Frames[2][8].ShouldBe(-1);
            Save(window, $"{language}-playback.png");

            var step = buttons.Single(b => b.Command == vm.StepFrameCommand);
            Click(window, step);
            vm.FrameIndex.ShouldBe(0);
            vm.IsPlaying.ShouldBeFalse();
            var missing = JsonNode.Parse(Tidy3dTimePipelineTests.Fixture)!;
            missing["field"]!.AsObject().Remove("frame_times");
            var unavailable = Tidy3dFieldPipelineTests.Parse(missing.ToJsonString());
            await vm.ShowAsync(unavailable.Field, FdtdFieldPowerCheck.Evaluate(unavailable.Field!.PortPower, unavailable));
            Dispatcher.UIThread.RunJobs();
            vm.HasField.ShouldBeTrue();
            vm.HasAnimation.ShouldBeFalse();
            play.IsVisible.ShouldBeFalse();
            seek.IsVisible.ShouldBeFalse();
            panel.GetVisualDescendants().OfType<TextBlock>().ShouldContain(t =>
                t.IsVisible && t.Text == localization.Translate("FieldView.NoTimeData"));
            vm.SourceText.ShouldContain("Tidy3D 3D");
            Save(window, $"{language}-unavailable.png");
        }
        finally
        {
            window.Close();
            localization.SetLanguage(previousLanguage);
            if (Directory.Exists(storage)) Directory.Delete(storage, true);
        }
    }

    private static void Save(Window window, string name)
    {
        ScreenshotArtifacts.SettleAnimations();
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var directory = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1758");
        Directory.CreateDirectory(directory);
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, name));
    }

    private static void Click(Window window, Button button)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }
}
