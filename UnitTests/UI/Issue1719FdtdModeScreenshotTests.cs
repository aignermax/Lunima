using System.Numerics;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual walkthrough for #1719: the component FDTD dialog with the 2D/3D selector and
/// its estimate, the memory block on a small machine, a running 3D solve with progress
/// and cancel, and a stored 3D result with its tag. No solver runs: the service is mocked.
/// Opt-in (<c>UI_SHOT_DIR</c>).
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1719FdtdModeScreenshotTests
{
    private const int DialogWidth = 1120;
    private const int DialogHeight = 760;
    private const long Gigabyte = 1L << 30;
    private const double BendFootprintUm = 12;

    [AvaloniaFact]
    public async Task CaptureFdtdModeWalkthrough()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return;
        var dir = Path.Combine(Environment.GetEnvironmentVariable("UI_SHOT_DIR")!, "issue-1719");
        Directory.CreateDirectory(dir);

        var (twoD, _) = Create(32 * Gigabyte);
        CaptureOnce(twoD, Path.Combine(dir, "01-mode-2d-estimate.png"));

        var (threeD, _) = Create(32 * Gigabyte);
        threeD.FdtdRun.Mode.Is3DMode = true;
        CaptureOnce(threeD, Path.Combine(dir, "02-mode-3d-estimate.png"));

        var (small, _) = Create(Gigabyte / 2);
        small.FdtdRun.Mode.Is3DMode = true;
        small.FdtdRun.Mode.IsRunEstimateBlocking.ShouldBeTrue();
        CaptureOnce(small, Path.Combine(dir, "03-3d-blocked-small-machine.png"));

        // A dialog closes by retiring its view model, so the running and finished states
        // are captured from one open dialog.
        var release = new TaskCompletionSource<FdtdSMatrixResult>();
        var (running, service) = Create(32 * Gigabyte);
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns(release.Task);
        running.FdtdRun.Mode.Is3DMode = true;
        var dialog = Open(running);
        var run = running.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
        for (int i = 0; i < 50 && !running.FdtdRun.Mode.HasRunProgress; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        running.FdtdRun.Mode.HasRunProgress.ShouldBeTrue();
        Snap(dialog, Path.Combine(dir, "04-3d-running-progress-cancel.png"));
        release.SetResult(Result(is3D: true));
        await run;
        running.SMatrixEntries.ShouldAllBe(e => e.DimensionalityTag == "3D");
        Snap(dialog, Path.Combine(dir, "05-3d-result-tagged.png"));
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static (ComponentSettingsDialogViewModel Vm, Mock<IFdtdSMatrixService> Service) Create(long availableBytes)
    {
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        component.WidthMicrometers = BendFootprintUm;
        component.HeightMicrometers = BendFootprintUm;
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("ready"));
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(Request()));
        vm.FdtdRun.Mode.AvailableMemoryBytes = () => availableBytes;
        vm.Configure("bend90", "bend90", "Bend 90° R=5 µm", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        return (vm, service);
    }

    private static FdtdSMatrixRequest Request() => new()
    {
        Polygons = new[]
        {
            new FdtdPolygon
            {
                Points = new[] { new FdtdPoint(0, -0.25), new FdtdPoint(BendFootprintUm, -0.25), new FdtdPoint(BendFootprintUm, BendFootprintUm) },
            },
        },
        Ports = new[] { new FdtdPort { Name = "in", X = 0 }, new FdtdPort { Name = "out", X = BendFootprintUm, Y = BendFootprintUm } },
    };

    private static FdtdSMatrixResult Result(bool is3D)
    {
        var s21 = new Complex(Math.Sqrt(0.97), 0);
        return new FdtdSMatrixResult
        {
            Success = true,
            Is3D = is3D,
            Ports = new[] { "in", "out" },
            Wavelengths = new[] { 1.31, 1.55 },
            Entries = new[]
            {
                new FdtdSEntry { Key = "out@0,in@0", Values = new[] { s21, s21 } },
                new FdtdSEntry { Key = "in@0,out@0", Values = new[] { s21, s21 } },
            },
            EnergySumPerInput = new Dictionary<string, double> { ["in@0"] = 0.97 },
        };
    }

    private static void CaptureOnce(ComponentSettingsDialogViewModel vm, string path)
    {
        var dialog = Open(vm);
        Snap(dialog, path);
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static CAP.Avalonia.Views.ComponentSettingsDialog Open(ComponentSettingsDialogViewModel vm)
    {
        var dialog = new CAP.Avalonia.Views.ComponentSettingsDialog
        {
            DataContext = vm, Width = DialogWidth, Height = DialogHeight,
        };
        dialog.Show();
        return dialog;
    }

    private static void Snap(CAP.Avalonia.Views.ComponentSettingsDialog dialog, string path)
    {
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
        var bitmap = dialog.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap!, path).Length.ShouldBeGreaterThan(0);
    }
}
