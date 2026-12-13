using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.Views;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>Exercises the real run button, Docker boundary, concise console and raw-log escape hatch.</summary>
[Collection("LocalizationSingleton")]
public class Issue1784FdtdLoggingTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OneClickRunsOnceAndDetailsPreserveRawOutput(bool success)
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        var processes = new NoisyProcesses(success);
        var solver = new DockerFdtdSMatrixService("test-image", "unused", "unused", processRunner: processes);
        var console = new ErrorConsoleService();
        var launcher = new Mock<IUrlLauncher>();
        var store = new Dictionary<string, ComponentSMatrixData>();
        await using var vm = new ComponentSettingsDialogViewModel(Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host,
                fdtdService: solver, errorConsole: console, urlLauncher: launcher.Object),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new()
            {
                Polygons = new[] { new FdtdPolygon { Points = new[]
                    { new FdtdPoint(0, 0), new FdtdPoint(8, 0), new FdtdPoint(8, 0.5) } } },
                Ports = new[] { new FdtdPort { Name = "in" }, new FdtdPort { Name = "out", X = 8 } }
            }));
        vm.FdtdRun.Mode.AvailableMemoryBytes = () => 64L << 30;
        vm.Configure("instance", "instance", "Waveguide", store,
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var window = new ComponentSettingsDialog { DataContext = vm };
        window.Show();
        try
        {
            Pump();
            Find(window, "RunDetails").IsVisible.ShouldBeFalse();
            Click(window, Find(window, "RunButton"));
            await processes.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Pump();
            vm.FdtdRun.SolverStatus.ShouldNotContain("100%");
            var running = vm.FdtdRun.RecalculateSMatrixCommand.ExecutionTask!;
            running.IsCompleted.ShouldBeFalse();
            vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeFalse();
            // ExecuteAsync can be called by another handler even when CanExecute is false.
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));
            processes.Complete.TrySetResult();
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            Pump();
            processes.RunCount.ShouldBe(1);
            store.ContainsKey("instance").ShouldBe(success);
            Directory.Exists(processes.WorkingDirectory).ShouldBeFalse();
            var text = string.Join("\n", console.Entries.Select(e => e.Message));
            text.Split('\n').Length.ShouldBeLessThanOrEqualTo(5);
            text.ShouldNotContain("ComplexWarning");
            text.ShouldNotContain("0%|");
            if (!success) text.ShouldContain("No guided light could be launched at port(s) b0");
            var path = vm.FdtdRun.RunLogPath;
            path.ShouldNotBeNullOrWhiteSpace();
            var raw = await File.ReadAllTextAsync(path!);
            raw.ShouldContain(NoisyProcesses.Noise);
            raw.ShouldContain(processes.Output);
            var details = Find(window, "RunDetails");
            details.IsEffectivelyVisible.ShouldBeTrue();
            Click(window, details);
            launcher.Verify(l => l.OpenFileOrDirectory(path!), Times.Once);
            Capture(window, success ? "success" : "error");
        }
        finally
        {
            processes.Complete.TrySetResult();
            await vm.StopAsync();
            window.Close();
            if (vm.FdtdRun.RunLogPath is { } path) File.Delete(path);
            LocalizationService.Instance.SetLanguage(language);
        }
    }

    private static Button Find(Window window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);

    private static void Click(Window window, Button button)
    {
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Pump();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static void Capture(Window window, string name)
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, name + ".png"));
    }

    private sealed class NoisyProcesses(bool success) : ISolverProcessRunner
    {
        internal static readonly string Noise = string.Concat(Enumerable.Repeat(
            "\r0%| | 0/2\r50%|████| 1/2\r100%|████| 2/2\n" +
            "meep ComplexWarning: Casting complex values to real discards the imaginary part\n" +
            "gplugins RuntimeWarning: invalid value encountered in divide\n", 16));
        internal string Output => success
            ? "{\"success\":true,\"ports\":[\"in\",\"out\"],\"wavelengths\":[1.55],\"s\":{\"out@0,in@0\":[[0.9,0]]}}"
            : "{\"success\":false,\"error\":\"No guided light could be launched at port(s) b0\"}";
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int RunCount { get; private set; }
        internal string? WorkingDirectory { get; private set; }

        public async Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo,
            string stdinPayload, TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null)
        {
            var verb = startInfo.ArgumentList[0];
            if (verb != "run")
                return new(SubprocessJsonRunner.Outcome.Completed, 0, verb == "version" ? "29.0" : "", "", null);
            RunCount++;
            WorkingDirectory = startInfo.WorkingDirectory;
            foreach (var line in Noise.Split('\n')) onStderrLine?.Invoke(line);
            Started.TrySetResult();
            await Complete.Task.WaitAsync(ct);
            return new(SubprocessJsonRunner.Outcome.Completed, success ? 0 : 1, Output, Noise, null);
        }
    }
}
