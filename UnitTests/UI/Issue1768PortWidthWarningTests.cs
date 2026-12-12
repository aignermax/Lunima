using System.Numerics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP_Core;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

[Collection("LocalizationSingleton")]
public class Issue1768PortWidthWarningTests
{
    [AvaloniaFact]
    public async Task BothHostsKeepFallbackWarningVisibleDuringAndAfterRun()
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        try
        {
            await RunHost(false);
            await RunHost(true);
            var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
            if (!string.IsNullOrEmpty(root))
                File.WriteAllText(Path.Combine(root, "issue-1768", "manifest.json"),
                    JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    private async Task RunHost(bool definition)
    {
        var request = ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
        {
            Success = true,
            Pins = [new() { Name = "in", X = -1, Angle = 180 }, new() { Name = "out", X = 20 }],
            Polygons = [new() { Layer = 1, Vertices = [(0, -0.4), (20, -0.4), (20, 0.4), (0, 0.4)] }],
        }, ["in", "out"]);
        var warning = request.GeometryWarnings.Single();
        var release = new TaskCompletionSource<FdtdSMatrixResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .Returns((FdtdSMatrixRequest actual, IProgress<string>? progress, CancellationToken _) =>
            {
                actual.Ports[0].Width.ShouldBe(0.5);
                actual.Ports[1].Width.ShouldBe(0.8, 1e-8);
                progress?.Report("Solving port in");
                entered.SetResult();
                return release.Task;
            });
        var console = new ErrorConsoleService();
        ComponentSMatrixData? stored = null;
        await using var vm = new ComponentSettingsDialogViewModel(
            Helpers.SParameterImportTestCatalog.Create(), Mock.Of<IFileDialogService>(), console,
            fdtdService: service.Object,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(request),
            definitionTarget: definition ? new FdtdDefinitionTarget(
                _ => Task.FromResult<FdtdSMatrixRequest?>(request), () => null, data => stored = data, () => true) : null);
        vm.Configure("guide", "guide", "Straight waveguide", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: definition ? null : TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var window = new Window { Width = 760, Height = 920,
            Content = new FdtdRunPanel { DataContext = vm, Margin = new global::Avalonia.Thickness(20) } };
        window.Show();
        var host = definition ? "definition" : "instance";
        try
        {
            Capture(window, host + "-initial", "The existing FDTD panel is ready to run.");
            var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Dispatcher.UIThread.RunJobs();
            vm.IsComputing.ShouldBeTrue();
            vm.SolverStatus.ShouldContain(warning);
            console.Entries.Count(e => e.Message == warning).ShouldBe(1);
            Capture(window, host + "-running", "The run identifies the input port using the 0.5 µm fallback.");
            release.SetResult(new FdtdSMatrixResult
            {
                Success = true, Ports = ["in", "out"], Wavelengths = [1.55],
                Entries = [new() { Key = "out@0,in@0", Values = [new Complex(0.95, 0)] }],
            });
            await run.WaitAsync(TimeSpan.FromSeconds(10));
            vm.IsComputing.ShouldBeFalse();
            vm.SolverStatus.ShouldContain(warning);
            if (definition) stored.ShouldNotBeNull();
            Capture(window, host + "-complete", "The completed run retains the port-width warning for review.");
        }
        finally
        {
            release.TrySetResult(FdtdSMatrixResult.Fail("Test closed"));
            await vm.StopAsync();
            window.Close();
        }
    }

    private readonly List<object> _shots = new();

    private void Capture(Window window, string name, string caption)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1768");
        Directory.CreateDirectory(directory);
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = $"{_shots.Count + 1:00}-{name}.png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }
}
