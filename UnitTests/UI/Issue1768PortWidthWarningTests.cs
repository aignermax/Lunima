using System.Numerics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FdtdRun;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.Services.PinGeometry;
using CAP_Core.Solvers.Fdtd.PinGeometry;
using CAP_Core.Solvers.Fdtd;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using Moq;
using Shouldly;
using UnitTests.ComponentSettings;
using Xunit;

namespace UnitTests.UI;

[Collection("LocalizationSingleton")]
public class Issue1768PortWidthWarningTests
{
    [AvaloniaFact]
    public async Task BothHostsKeepLocalizedWarningThroughEveryRunPhase()
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            foreach (var cloud in new[] { false, true })
            {
                LocalizationService.Instance.SetLanguage(cloud ? "de" : "en");
                await RunHost(false, cloud);
                await RunHost(true, cloud);
            }
            var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
            if (!string.IsNullOrEmpty(root))
                File.WriteAllText(Path.Combine(root, "issue-1768", "manifest.json"),
                    JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedSolveRetainsWarningInBothHosts(bool definition)
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("de");
        try
        {
            var service = new Mock<IFdtdSMatrixService>();
            service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(FdtdAvailability.Available("ready"));
            service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(FdtdSMatrixResult.Fail("solver failure"));
            await using var host = new PortWidthWarningHost(definition, false, service.Object);
            await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
            host.Run.SolverStatus.ShouldContain("solver failure");
            host.Run.SolverStatus.ShouldContain("Warnung:");
            host.Run.SolverStatus.ShouldContain("'in'");
            host.Run.SolverStatus.ShouldContain("0,5 µm");
            host.HasResult().ShouldBeFalse();
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    private async Task RunHost(bool definition, bool cloud)
    {
        var warning = PinDiagnosticText.Format(PreviewPinGeometry.Check(PortWidthWarningHost.Preview()).Single());
        warning.ShouldStartWith(cloud ? "Warnung:" : "Warning:");
        warning.ShouldContain(cloud ? "0,5 µm" : "0.5 µm");
        var release = new TaskCompletionSource<FdtdSMatrixResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var estimate = new TaskCompletionSource<FdtdCostEstimate>(TaskCreationOptions.RunContinuationsAsynchronously);
        var estimating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var local = new Mock<IFdtdSMatrixService>();
        var remote = new Mock<ComponentSettingsDialogCloudFlowTests.CloudService>();
        IProgress<string>? progress = null;
        Task<FdtdSMatrixResult> Solve(FdtdSMatrixRequest actual, IProgress<string>? reporter, CancellationToken ct)
        {
            actual.Ports[0].Width.ShouldBe(0.5);
            actual.Ports[1].Width.ShouldBe(0.8, 1e-8);
            PinDiagnosticText.Format(actual.PinDiagnostics.Single()).ShouldBe(warning);
            progress = reporter;
            entered.SetResult();
            return release.Task.WaitAsync(ct);
        }
        local.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        remote.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        local.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .Returns(Solve);
        remote.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .Returns(Solve);
        remote.Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .Returns((FdtdSMatrixRequest _, CancellationToken ct) => { estimating.SetResult(); return estimate.Task.WaitAsync(ct); });
        await using var host = new PortWidthWarningHost(definition, cloud, cloud ? remote.Object : local.Object);
        var vm = host.Run;
        var prefix = (definition ? "definition" : "instance") + (cloud ? "-de-cloud" : "-en-local");
        try
        {
            Capture(host.Window, prefix + "-initial", "The current host exposes the shared FDTD action bar.");
            var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
            if (cloud)
            {
                await estimating.Task.WaitAsync(TimeSpan.FromSeconds(10));
                vm.SolverStatus.ShouldContain(warning);
                Capture(host.Window, prefix + "-estimate", "The German width warning remains visible during cost estimation.");
                estimate.SetResult(new FdtdCostEstimate { Success = true, EstimatedCredits = 1.5, SimulationCount = 2 });
                await run.WaitAsync(TimeSpan.FromSeconds(10));
                vm.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
                vm.SolverStatus.ShouldContain(warning);
                entered.Task.IsCompleted.ShouldBeFalse("no solve before explicit confirmation");
                Capture(host.Window, prefix + "-confirm", "The cost confirmation retains the German width warning.");
                run = vm.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
            }
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.IsComputing.ShouldBeTrue();
            vm.SolverStatus.ShouldContain(warning);
            progress!.Report("Solving port in");
            Dispatcher.UIThread.RunJobs();
            vm.SolverStatus.ShouldContain("Solving port in");
            vm.SolverStatus.ShouldContain(warning);
            host.Console.Entries.Count(e => e.Message == warning).ShouldBe(1);
            Capture(host.Window, prefix + "-running", "Solver progress retains the exact pin name and declared/measured widths.");
            release.SetResult(new FdtdSMatrixResult
            {
                Success = true, Is3D = cloud, Ports = ["in", "out"], Wavelengths = [1.55],
                Entries = [new() { Key = "out@0,in@0", Values = [new Complex(0.95, 0)] }],
            });
            await run.WaitAsync(TimeSpan.FromSeconds(10));
            vm.IsComputing.ShouldBeFalse();
            vm.SolverStatus.ShouldContain(warning);
            host.HasResult().ShouldBeTrue();
            Capture(host.Window, prefix + "-complete", "The completed run retains the width warning beside its result.");
        }
        finally
        {
            release.TrySetResult(FdtdSMatrixResult.Fail("Test closed"));
            estimate.TrySetResult(FdtdCostEstimate.Fail("Test closed"));
        }
    }

    private readonly List<object> _shots = new();

    private void Capture(Window window, string name, string caption)
    {
        Dispatcher.UIThread.RunJobs();
        var bar = window.GetVisualDescendants().OfType<FdtdRunActionBar>().Single();
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        var status = ((FdtdRunViewModel)bar.DataContext!).SolverStatus;
        if (status.Length > 0)
            bar.GetVisualDescendants().OfType<SelectableTextBlock>()
                .ShouldContain(t => t.Text == status && t.IsEffectivelyVisible, "the run status stays in the pinned action bar");
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1768");
        Directory.CreateDirectory(directory);
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = $"{_shots.Count + 1:00}-{name}.png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }
}
