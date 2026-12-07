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
/// also writes PNGs + manifest.json to <c>UI_SHOT_DIR/laser-output-power/</c>.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class LaserOutputPowerScreenshotTests
{
    private const int PanelWidth = 460;
    private const int PanelHeight = 760;
    private const int CaptureAttempts = 3;

    [AvaloniaFact]
    public void Editor_ShowsTheLaserPowerInMilliwatts_AndTheEmittedPowerInMilliwattsAndDbm()
    {
        var (window, coupler) = OpenEditor();
        var shotDir = PrepareShotDirectory();
        var manifest = new List<object>();
        try
        {
            EmittedReadout(window).ShouldContain(Formatted("{0:F3} mW", 1.0));
            EmittedReadout(window).ShouldContain(Formatted("({0:F2} dBm)", 0.0));
            Capture(window, shotDir, "01-default-1mw.png", manifest,
                "Default laser: 1 mW output power (0 dBm); with full relative input power it emits 1 mW.");

            PowerField(window).Value = 2.5m;
            coupler.LaserConfig!.InputPower = 0.4;
            Dispatcher.UIThread.RunJobs();

            PowerField(window).Value.ShouldBe(2.5m);
            coupler.Component.LaserOutputPowerMw.ShouldBe(2.5);
            EmittedReadout(window).ShouldContain(Formatted("{0:F3} mW", 1.0));
            Capture(window, shotDir, "02-2p5mw-at-40-percent.png", manifest,
                "2.5 mW laser at 40 % relative input power: the editor shows that it emits 1 mW (0.00 dBm).");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }

        if (shotDir != null)
            ScreenshotArtifacts.WriteText(Path.Combine(shotDir, "manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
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

        var window = new Window
        {
            Width = PanelWidth,
            Height = PanelHeight,
            Content = new ScrollViewer { Content = new SelectedComponentPropertiesPanel { DataContext = vm } },
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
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
        var outputDir = Path.Combine(shotRoot, "laser-output-power");
        Directory.CreateDirectory(outputDir);
        foreach (var stale in Directory.GetFiles(outputDir, "*.png"))
            File.Delete(stale);
        return outputDir;
    }

    private static void Capture(Window window, string? shotDir, string file, List<object> manifest, string caption)
    {
        if (shotDir == null)
            return;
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
