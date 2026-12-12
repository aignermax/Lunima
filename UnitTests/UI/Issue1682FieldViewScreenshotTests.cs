using System.Numerics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.Controls.HelpAnimations;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual walkthrough for #1682: the component FDTD dialog after a run with a captured
/// light field — |E|² heat map over the outline, a mid-animation frame, and the (?) help
/// animation at three phases. Opt-in (<c>UI_SHOT_DIR</c>). By default the field is the
/// synthetic bend; set <c>LUNIMA_FIELD_OUTPUT</c> (bridge stdout) and <c>LUNIMA_FIELD_SPEC</c>
/// (its request JSON) to render a real Meep run instead.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1682FieldViewScreenshotTests
{
    private const int DialogWidth = 680;
    private const int DialogHeight = 1040;
    private const double ScrollMarginTop = 40;

    [AvaloniaFact]
    public async Task CaptureFieldViewWalkthrough()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return;
        var dir = Path.Combine(Environment.GetEnvironmentVariable("UI_SHOT_DIR")!, "issue-1682");
        Directory.CreateDirectory(dir);

        var storeDir = Path.Combine(Path.GetTempPath(), "lunima-1682-shots-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vm = CreateDialog(new FdtdFieldStore(storeDir), LoadResult());
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasField.ShouldBeTrue();

            CaptureDialog(vm, Path.Combine(dir, "01-heatmap-1550nm.png"));
            vm.FdtdRun.FieldView.TogglePlayCommand.Execute(null);
            for (int i = 0; i < vm.FdtdRun.FieldView.FrameCount * 2 / 5; i++)
                vm.FdtdRun.FieldView.Tick();
            vm.FdtdRun.FieldView.TogglePlayCommand.Execute(null);
            CaptureDialog(vm, Path.Combine(dir, "02-animation-frame.png"));
            vm.FdtdRun.FieldView.SelectedWavelengthIndex = 0;
            CaptureDialog(vm, Path.Combine(dir, "03-heatmap-first-wavelength.png"));

            var helpShots = FieldViewHelpAnimation.ShowcasePhases
                .Select((phase, i) => CaptureHelp(phase, Path.Combine(dir, $"{4 + i:00}-help-phase-{phase:0.0}.png")))
                .ToList();
            helpShots.Distinct(StringComparer.Ordinal).Count().ShouldBe(helpShots.Count, "the help animation must move");
        }
        finally
        {
            if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
        }
    }

    private static FdtdSMatrixResult LoadResult()
    {
        var output = Environment.GetEnvironmentVariable("LUNIMA_FIELD_OUTPUT");
        var spec = Environment.GetEnvironmentVariable("LUNIMA_FIELD_SPEC");
        if (File.Exists(output) && File.Exists(spec))
        {
            var request = new FdtdSMatrixRequest { Polygons = ReadPolygons(spec) };
            var real = FdtdJsonContract.ParseOutput(File.ReadAllText(output), request: request, solverLabel: "Meep");
            real.Field.ShouldNotBeNull(real.FieldError);
            return Rename(real);
        }

        var s21 = new Complex(Math.Sqrt(0.8), 0);
        return new FdtdSMatrixResult
        {
            Success = true,
            Ports = new[] { "in", "out" },
            Wavelengths = new[] { 1.5, 1.55, 1.6 },
            Entries = new[] { new FdtdSEntry { Key = "out@0,in@0", Values = new[] { s21, s21, s21 } } },
            Field = SyntheticFieldFactory.Bend() with { PortPower = new FdtdFieldPortPower("in", "out", 1.55, 1, 0.99, 1, 0.8) },
        };
    }

    /// <summary>The test component's pins are "in"/"out"; Meep names them o1/o2.</summary>
    private static FdtdSMatrixResult Rename(FdtdSMatrixResult r)
    {
        static string Map(string s) => s.Replace("o1", "in").Replace("o2", "out");
        var field = r.Field!;
        return new FdtdSMatrixResult
        {
            Success = true,
            Is3D = r.Is3D,
            Ports = r.Ports.Select(Map).ToList(),
            Wavelengths = r.Wavelengths,
            Entries = r.Entries.Select(e => new FdtdSEntry { Key = Map(e.Key), Values = e.Values }).ToList(),
            EnergySumPerInput = r.EnergySumPerInput.ToDictionary(kv => Map(kv.Key), kv => kv.Value),
            Field = field with
            {
                ExcitedPort = Map(field.ExcitedPort),
                PortPower = field.PortPower! with
                {
                    InputPort = Map(field.PortPower.InputPort),
                    OutputPort = Map(field.PortPower.OutputPort),
                },
            },
        };
    }

    private static IReadOnlyList<FdtdPolygon> ReadPolygons(string specPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(specPath));
        return doc.RootElement.GetProperty("polygons").EnumerateArray().Select(p => new FdtdPolygon
        {
            Layer = p.GetProperty("layer").GetInt32(),
            Points = p.GetProperty("points").EnumerateArray()
                .Select(pt => new FdtdPoint(pt[0].GetDouble(), pt[1].GetDouble())).ToList(),
        }).ToList();
    }

    private static ComponentSettingsDialogViewModel CreateDialog(FdtdFieldStore store, FdtdSMatrixResult result)
    {
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("ready"));
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(result);
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object, fieldStore: store),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest()));
        vm.Configure("bend90", "bend90", "Bend 90° R=2 µm", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        return vm;
    }

    private static void CaptureDialog(ComponentSettingsDialogViewModel vm, string path)
    {
        var dialog = new CAP.Avalonia.Views.ComponentSettingsDialog
        {
            DataContext = vm, Width = DialogWidth, Height = DialogHeight,
        };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var panel = dialog.GetVisualDescendants().OfType<FdtdFieldPanel>().Single();
        var scroller = panel.FindAncestorOfType<ScrollViewer>()!;
        var top = panel.TranslatePoint(new global::Avalonia.Point(0, 0), scroller)!.Value.Y;
        scroller.Offset = scroller.Offset.WithY(scroller.Offset.Y + top - ScrollMarginTop);
        PumpRenderLoop();
        var bitmap = dialog.CaptureRenderedFrame();
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
        bitmap.ShouldNotBeNull();
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap!, path).Length.ShouldBeGreaterThan(0);
    }

    /// <summary>Renders the help at one loop position; returns a hash of the PNG bytes.</summary>
    private static string CaptureHelp(double progress, string path)
    {
        var window = new Window { Width = 400, Height = 380, Content = new FdtdFieldHelpFlyout() };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var animation = window.GetVisualDescendants().OfType<FieldViewHelpAnimation>().Single();
        animation.AutoPlay = false;
        animation.Progress = progress;
        PumpRenderLoop();
        var bitmap = window.CaptureRenderedFrame();
        window.Close();
        bitmap.ShouldNotBeNull();
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap!, path).Length.ShouldBeGreaterThan(0);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
    }

    private static void PumpRenderLoop()
    {
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
    }
}
