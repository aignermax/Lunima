using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Views.Panels;
using CAP.Avalonia.Services.Localization;
using UnitTests.UI.Showcase;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Properties.Editors;
using Shouldly;
using UnitTests.Analysis.AnalysisOutput;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The light-source editor's absolute laser output power: the mW field with its unit and the
/// emitted power in mW and dBm. Always checks the rendered editor; with <c>UI_SHOT_DIR</c> set it
/// also writes PNGs + manifest.json to <c>UI_SHOT_DIR/issue-1639/</c>.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class LaserOutputPowerScreenshotTests
{
    private const int PanelWidth = 1800;
    private const int PanelHeight = 900;
    private const int CaptureAttempts = 3;

    [AvaloniaFact]
    public void Editor_ShowsTheLaserPowerInMilliwatts_AndTheEmittedPowerInMilliwattsAndDbm()
    {
        var shotDir = PrepareShotDirectory();
        var manifest = new List<object>();
        var previousLanguage = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            foreach (var language in new[] { "en", "de" })
            {
                LocalizationService.Instance.SetLanguage(language);
                CaptureEditorStates(language, shotDir, manifest);
            }
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previousLanguage);
        }
        if (shotDir != null)
            ScreenshotArtifacts.WriteText(Path.Combine(shotDir, "manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void CaptureEditorStates(string language, string? shotDir, List<object> manifest)
    {
        var (window, coupler) = OpenEditor();
        var offset = language == "en" ? 0 : 4;
        try
        {
            EmittedReadout(window).ShouldContain(Formatted("{0:F3} mW", 1.0));
            EmittedReadout(window).ShouldContain(Formatted("({0:F2} dBm)", 0.0));
            Capture(window, shotDir, $"{offset + 1:00}-{language}-default.png", manifest,
                "The default source emits 1 mW at full relative input.");

            PowerField(window).Value = 2.5m;
            window.GetVisualDescendants().OfType<Slider>().Single(s => s.Maximum == 1).Value = 0.4;
            Dispatcher.UIThread.RunJobs();
            coupler.LaserConfig!.InputPower.ShouldBe(0.4);
            coupler.Component.LaserOutputPowerMw.ShouldBe(2.5);
            EmittedReadout(window).ShouldContain(Formatted("{0:F3} mW", 1.0));
            Capture(window, shotDir, $"{offset + 2:00}-{language}-changed.png", manifest,
                "A 2.5 mW laser at 40% relative input emits 1 mW.");

            window.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.IsChecked == true
                && t.OnContent?.ToString() == LocalizationService.Instance.Translate("SelectedProps.LaserOn")).IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            coupler.LaserConfig.IsEnabled.ShouldBeFalse();
            EmittedReadout(window).ShouldContain(Formatted("{0:F3} mW", 0.0));
            PowerField(window).IsEnabled.ShouldBeFalse();
            Capture(window, shotDir, $"{offset + 3:00}-{language}-disabled.png", manifest,
                "The disabled source emits zero power and keeps its configured laser power.");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
        var help = new Window { Width = 460, Height = 900, Content = new LaserHelpFlyout() };
        help.Show();
        try
        {
            Capture(help, shotDir, $"{offset + 4:00}-{language}-help.png", manifest,
                "Contextual help explains relative power, mW and dBm with an illustrated example.");
        }
        finally { help.Close(); }
    }

    private static (Window Window, ComponentViewModel Coupler) OpenEditor()
    {
        var canvas = new DesignCanvasViewModel();
        var coupler = AnalysisOutputTestBed.AddCoupler(canvas, x: 60, y: 60);
        coupler.Component.Identifier = "grating_coupler_1";
        coupler.Component.HumanReadableName = "Grating Coupler";
        var vm = MainViewModelTestHelper.CreateMainViewModel(canvas: canvas);
        canvas.SelectedComponent = coupler;
        vm.RightPanel.SelectedComponentEditor = new LightSourceEditorViewModel(coupler);

        var window = ShowcaseCircuit.BootMainWindow(vm, PanelWidth, PanelHeight);
        return (window, coupler);
    }

    // The editor formats with the UI culture, like the panel's other numeric readouts.
    private static string Formatted(string format, double value) =>
        string.Format(CultureInfo.CurrentCulture, format, value);

    private static NumericUpDown PowerField(Window window) =>
        window.GetVisualDescendants().OfType<NumericUpDown>()
            .Single(field => field.Name == "LaserOutputPowerMwEditor");

    private static string EmittedReadout(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Select(block => string.Concat(block.Inlines?.OfType<Run>().Select(run => run.Text) ?? []))
            .Single(text => text.Contains("dBm"));

    private static string? PrepareShotDirectory()
    {
        var shotRoot = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(shotRoot))
            return null;
        var outputDir = Path.Combine(shotRoot, "issue-1639");
        Directory.CreateDirectory(outputDir);
        foreach (var stale in Directory.GetFiles(outputDir, "*.png"))
            File.Delete(stale);
        return outputDir;
    }

    private static void Capture(Window window, string? shotDir, string file, List<object> manifest, string caption)
    {
        if (shotDir == null)
            return;
        ScreenshotArtifacts.SettleAnimations();
        WriteableBitmap? bitmap = null;
        for (int attempt = 0; attempt < CaptureAttempts; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            if (frame == null)
                continue;
            bitmap?.Dispose();
            bitmap = frame;
        }
        bitmap.ShouldNotBeNull($"CaptureRenderedFrame stayed null after {CaptureAttempts} attempts for {file}");
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(shotDir, file));
        manifest.Add(new { file, caption });
    }
}
