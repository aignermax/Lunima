using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Controls.Canvas.ActiveTool;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.Views;
using Avalonia.VisualTree;
using Shouldly;
using SkiaSharp;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual documentation of the active-tool indicator (#1868): the "Inspect modes · Esc" label
/// next to the pointer, the highlighted Probe button and the corner chip, in English and German.
/// PNGs land in <c>docs/pr-media/active-tool-indicator/</c> with <c>CAP_UPDATE_PR_MEDIA=1</c>
/// (a temp folder otherwise). The headless renderer draws no OS cursor, only the label.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class Issue1868ActiveToolScreenshotTests
{
    private const int CropWidth = 760;
    private const int CropHeight = 420;

    [AvaloniaFact]
    public async Task CaptureActiveToolLabel()
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("active-tool-indicator");
        Directory.CreateDirectory(dir);
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            await CaptureAsync(dir, SupportedLanguage.English, "en");
            await CaptureAsync(dir, SupportedLanguage.German, "de");
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
        }
    }

    private static async Task CaptureAsync(string dir, SupportedLanguage language, string suffix)
    {
        LocalizationService.Instance.SetLanguage(language.Code);
        var (vm, window, _) = await ShowcaseCircuit.BootStagedMainWindowAsync();
        try
        {
            vm.CanvasInteraction.SetProbeModeCommand.Execute(null);
            var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().First();
            var label = window.GetVisualDescendants().OfType<ActiveToolCursorLabel>().Single();
            var pointer = canvas.TranslatePoint(new Point(canvas.Bounds.Width * 0.45, canvas.Bounds.Height * 0.4), window)!.Value;
            window.MouseMove(pointer);
            window.MouseMove(pointer + new Vector(1, 1));
            Dispatcher.UIThread.RunJobs();
            label.IsVisible.ShouldBeTrue();
            label.Text.ShouldBe(vm.CanvasInteraction.ActiveToolText);
            canvas.Cursor.ShouldBeSameAs(canvas.ToolCursors.For(InteractionMode.Probe));

            using var frame = window.CaptureRenderedFrame();
            frame.ShouldNotBeNull("render miss");
            var full = Path.Combine(dir, $"01-probe-label-window-{suffix}.png");
            var bytes = ScreenshotArtifacts.SavePng(frame!, full);
            SaveCrop(bytes, pointer, Path.Combine(dir, $"02-probe-label-closeup-{suffix}.png"));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>A close-up around the pointer, so the small label is readable in the PR.</summary>
    private static void SaveCrop(byte[] png, Point pointer, string path)
    {
        using var source = SKBitmap.Decode(png);
        int left = Math.Clamp((int)pointer.X - CropWidth / 2, 0, source.Width - CropWidth);
        int top = Math.Clamp((int)pointer.Y - CropHeight / 2, 0, source.Height - CropHeight);
        using var crop = new SKBitmap();
        source.ExtractSubset(crop, new SKRectI(left, top, left + CropWidth, top + CropHeight)).ShouldBeTrue();
        using var image = SKImage.FromBitmap(crop);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        ScreenshotArtifacts.WriteBytes(path, data.ToArray());
    }
}
