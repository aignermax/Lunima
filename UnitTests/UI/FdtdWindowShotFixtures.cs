using System.Numerics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.Setup;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using UnitTests.Solvers.Fdtd.FieldView.Volume;
using UnitTests.Solvers.Fdtd.Setup;

namespace UnitTests.UI;

/// <summary>
/// Fixtures of the FDTD window screenshots: a gated solver returning synthetic bend fields,
/// a configured instance dialog, layout checks and a PNG writer with a manifest.
/// </summary>
internal sealed class FdtdWindowShotFixtures
{
    internal const string Folder = "fdtd-window-redesign";
    private readonly List<object> _shots = new();

    /// <summary>Solver whose next result is released by <see cref="Complete"/>.</summary>
    internal sealed class GatedSolver : IFdtdSMatrixService, IFdtdSetupService
    {
        private TaskCompletionSource<FdtdSMatrixResult> _next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal (string In, string Out) Ports { get; init; } = ("in", "out");
        public Task<FdtdAvailability> CheckAvailabilityAsync(CancellationToken ct = default) =>
            Task.FromResult(FdtdAvailability.Available("ready"));
        public async Task<FdtdSMatrixResult> SolveAsync(FdtdSMatrixRequest request, IProgress<string>? progress = null,
            CancellationToken ct = default)
        {
            try { return await _next.Task.WaitAsync(ct); }
            finally { _next = new(TaskCreationOptions.RunContinuationsAsynchronously); }
        }
        public Task<FdtdSMatrixResult> PreviewSetupAsync(FdtdSMatrixRequest request, CancellationToken ct = default) =>
            Task.FromResult(new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup() });
        internal void Complete(bool is3D)
        {
            _next.SetResult(Result(is3D, Ports.In, Ports.Out));
        }
    }

    /// <summary>A successful run with a synthetic bend field (2D with setup, or 3D with a volume).</summary>
    internal static FdtdSMatrixResult Result(bool is3D, string input, string output)
    {
        var s21 = new Complex(Math.Sqrt(0.8), 0);
        var power = new FdtdFieldPortPower(input, output, 1.55, 1, 0.99, 1, 0.8);
        var field = is3D
            ? SyntheticFieldVolumeFactory.FieldWithVolume() with { ExcitedPort = input, PortPower = power }
            : SyntheticFieldFactory.Bend() with { Setup = FdtdSetupTests.Setup(), ExcitedPort = input, PortPower = power };
        return new FdtdSMatrixResult
        {
            Success = true, Is3D = is3D,
            Ports = new[] { input, output },
            Wavelengths = new[] { 1.5, 1.55, 1.6 },
            Entries = new[] { new FdtdSEntry { Key = $"{output}@0,{input}@0", Values = new[] { s21, s21, s21 } } },
            Field = field,
        };
    }

    /// <summary>
    /// An instance dialog view model for a placed waveguide, wired to <paramref name="run"/>; its
    /// requests carry <paramref name="geometryWarnings"/> like a port without a resolvable width.
    /// </summary>
    internal static ComponentSettingsDialogViewModel InstanceDialog(Func<IFdtdRunHost, FdtdRunViewModel> run,
        IReadOnlyList<FdtdPortWidthWarning>? geometryWarnings = null)
    {
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var vm = new ComponentSettingsDialogViewModel(Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: run,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest
            {
                CaptureField = true,
                GeometryWarnings = geometryWarnings ?? Array.Empty<FdtdPortWidthWarning>(),
            }));
        vm.Configure("bend90", "bend90", "Bend 90° R=2 µm", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        vm.FdtdRun.Mode.AvailableMemoryBytes = () => 64L << 30;
        vm.FdtdRun.RefreshRunEstimate();
        return vm;
    }

    /// <summary>
    /// No visible text or control is cut off: each lies inside the window (horizontally inside
    /// its scrolling pane), no single-line text is wider than its box and no button is squeezed.
    /// </summary>
    internal static void AssertNothingClipped(Window window)
    {
        Pump();
        var client = new Rect(window.ClientSize).Inflate(1);
        foreach (var control in window.GetVisualDescendants().OfType<Control>()
                     .Where(c => c.IsEffectivelyVisible && c is TextBlock or Button or ComboBox or ListBox))
        {
            if (control.TranslatePoint(new Point(0, 0), window) is not { } origin || control.Bounds.Width <= 0) continue;
            var box = new Rect(origin, control.Bounds.Size);
            var label = $"{control.GetType().Name} '{(control as TextBlock)?.Text}' at {box}";
            if (control.FindAncestorOfType<ScrollViewer>() is { } scroller && scroller.TranslatePoint(new Point(0, 0), window) is { } pane)
            {
                box.Left.ShouldBeGreaterThanOrEqualTo(pane.X - 1, label);
                box.Right.ShouldBeLessThanOrEqualTo(pane.X + scroller.Bounds.Width + 1, label);
            }
            else
                client.Contains(box).ShouldBeTrue($"{label} leaves the {client} window");
            if (control is TextBlock { TextWrapping: TextWrapping.NoWrap, TextTrimming: var trimming } text
                && trimming == TextTrimming.None)
                text.TextLayout.Width.ShouldBeLessThanOrEqualTo(text.Bounds.Width + 1, label + " is cut off");
            if (control is Button or ComboBox or ListBox)
                (control.DesiredSize.Width - control.Margin.Left - control.Margin.Right)
                    .ShouldBeLessThanOrEqualTo(control.Bounds.Width + 1, label + " is squeezed");
        }
    }

    /// <summary>
    /// The primary Run button sits in the sticky action bar: visible, inside the window and not
    /// in any scroller, so it cannot slip below the fold however long the inspector grows.
    /// </summary>
    internal static void AssertRunActionPinned(Window window)
    {
        Pump();
        var bar = window.GetVisualDescendants().OfType<CAP.Avalonia.Controls.FdtdRun.FdtdRunActionBar>().Single();
        var run = bar.FindControl<Button>("RunButton")!;
        run.IsEffectivelyVisible.ShouldBeTrue();
        run.FindAncestorOfType<ScrollViewer>().ShouldBeNull("the action bar lies outside the inspector scroller");
        var origin = run.TranslatePoint(new Point(0, 0), window)!.Value;
        new Rect(window.ClientSize).Contains(new Rect(origin, run.Bounds.Size)).ShouldBeTrue("Run stays on screen");
    }

    /// <summary>Saves the rendered window as <paramref name="name"/>.png under UI_SHOT_DIR.</summary>
    internal void Capture(Window window, string name, string caption)
    {
        Pump();
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, Folder);
        Directory.CreateDirectory(directory);
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = name + ".png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }

    /// <summary>Writes the captions of this run's shots next to them.</summary>
    internal void WriteManifest(string suffix)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root) || _shots.Count == 0) return;
        File.WriteAllText(Path.Combine(root, Folder, $"manifest-{suffix}.json"),
            JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Runs pending jobs and render ticks so layout and bitmaps settle.</summary>
    internal static void Pump()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }
}
