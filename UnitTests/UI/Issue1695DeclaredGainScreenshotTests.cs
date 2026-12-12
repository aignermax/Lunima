using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Simulation.Snapshots;
using Xunit;

namespace UnitTests.UI;

/// <summary>Exercises the real simulation failure command and captures its existing console surface.</summary>
[Collection("LocalizationSingleton")]
[Trait("Category", "UiScreenshots")]
public sealed class Issue1695DeclaredGainScreenshotTests
{
    /// <summary>A declared-gain loop reports no valid result in the selected UI language.</summary>
    [AvaloniaFact]
    public async Task DeclaredGainFailure_EnglishAndGerman()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        var outputRoot = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        var directory = outputRoot == null ? null : Path.Combine(outputRoot, "issue-1695");
        if (directory != null) Directory.CreateDirectory(directory);
        var manifest = new List<object>();
        try
        {
            var step = 1;
            foreach (var language in new[] { "en", "de" })
            {
                LocalizationService.Instance.SetLanguage(language);
                var (components, wires) = DeclaredGainSteadyStateTests.Circuit(0.75);
                StageCircuit(components, wires, language);
                components[0].IsUserMarkedLightSource = true;
                var canvas = new DesignCanvasViewModel();
                foreach (var component in components) canvas.Components.Add(new ComponentViewModel(component));
                foreach (var wire in wires)
                {
                    canvas.ConnectionManager.AddExistingConnection(wire);
                    canvas.Connections.Add(new WaveguideConnectionViewModel(wire));
                }
                using var vm = MainViewModelTestHelper.CreateMainViewModel(canvas: canvas);
                vm.Home.IsHomeVisible = false;
                var shell = new MainShellView { DataContext = vm };
                var window = new Window { Width = 1280, Height = 800, Content = shell };
                window.Show();
                try
                {
                    await vm.RunSimulationCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(20));
                    Dispatcher.UIThread.RunJobs();
                    var expected = LocalizationService.Instance.Translate("Analysis.Circuit.DeclaredGainNonConvergence");
                    vm.StatusText.ShouldBe(expected);
                    vm.IsSimulating.ShouldBeFalse();
                    canvas.PowerFlowVisualizer.CurrentResult.ShouldBeNull();
                    vm.BottomPanel.ErrorConsole.IsVisible.ShouldBeTrue();
                    vm.BottomPanel.ErrorConsole.DisplayEntries.ShouldContain(entry => entry.Text.Contains(expected));
                    if (language == "de")
                        vm.BottomPanel.ErrorConsole.DisplayEntries.ShouldNotContain(entry => entry.Text.Contains("No converged steady state"));
                    if (directory != null)
                    {
                        var file = $"{step++:00}-declared-gain-failure-{language}.png";
                        await Task.Delay(300);
                        Dispatcher.UIThread.RunJobs();
                        using var bitmap = window.CaptureRenderedFrame();
                        bitmap.ShouldNotBeNull();
                        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file));
                        manifest.Add(new { file, caption = $"Declared-gain simulation failure on the existing error console ({language})." });
                    }
                }
                finally
                {
                    shell.ReleaseBindings();
                    window.Close();
                    await vm.StopAsync();
                }
            }
            if (directory != null)
                ScreenshotArtifacts.WriteText(Path.Combine(directory, "manifest.json"),
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
        }
    }

    private static void StageCircuit(CAP_Core.Components.Core.Component[] components,
        CAP_Core.Components.Connections.WaveguideConnection[] wires, string language)
    {
        var names = language == "de"
            ? new[] { "Einspeisung", "Verstärkung ×2", "Dämpfung ×0,75" }
            : new[] { "Injection", "Gain ×2", "Attenuation ×0.75" };
        for (var i = 0; i < components.Length; i++)
        {
            var component = components[i];
            component.HumanReadableName = names[i];
            component.PhysicalX = i == 0 ? 100 : 350;
            component.PhysicalY = i == 2 ? 300 : 100;
            component.WidthMicrometers = 150;
            component.HeightMicrometers = 60;
        }
        PlacePin(components[0].PhysicalPins[0], 0, 30, 180);
        PlacePin(components[0].PhysicalPins[1], 75, 60, 270);
        PlacePin(components[0].PhysicalPins[2], 150, 30, 0);
        PlacePin(components[1].PhysicalPins[0], 0, 30, 180);
        PlacePin(components[1].PhysicalPins[1], 75, 60, 270);
        PlacePin(components[2].PhysicalPins[0], 75, 0, 90);
        PlacePin(components[2].PhysicalPins[1], 0, 30, 180);
        foreach (var wire in wires)
        {
            var (x1, y1) = wire.StartPin.GetAbsolutePosition();
            var (x2, y2) = wire.EndPin.GetAbsolutePosition();
            var path = new CAP_Core.Routing.RoutedPath();
            path.Segments.Add(new CAP_Core.Routing.StraightSegment(x1, y1, x2, y2, 0));
            wire.RestoreCachedPath(path);
        }
        new CAP_Core.Analysis.DesignValidator().Validate(wires, components,
            [components[0].PhysicalPins[0]]).ShouldBeEmpty();
    }

    private static void PlacePin(CAP_Core.Components.Core.PhysicalPin pin, double x, double y, double angle)
    {
        pin.OffsetXMicrometers = x;
        pin.OffsetYMicrometers = y;
        pin.AngleDegrees = angle;
    }
}
