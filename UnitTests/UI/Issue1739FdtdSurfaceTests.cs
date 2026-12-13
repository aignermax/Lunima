using System.Numerics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FdtdRun;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using UnitTests.UI.Flows;
using Xunit;

namespace UnitTests.UI;

/// <summary>Exercises the canvas edit dispatcher and both hosts of the shared FDTD surface.</summary>
[Collection("LocalizationSingleton")]
public class Issue1739FdtdSurfaceTests
{
    private readonly List<object> _shots = new();
    private const long AmpleMemory = 64L << 30;

    [AvaloniaFact]
    public async Task RightClickEditorsAndSettingsExposeTheSameRunJourney()
    {
        foreach (var bundled in new[] { true, false })
        {
            var solver = new ControlledSolver();
            using var host = new UiFlowTestHost(fdtd: solver);
            var template = bundled
                ? host.Vm.LeftPanel.AllTemplates.Single(t => t.Name == "Y-Branch 1550")
                : AddRawCodeDefinition(host);
            var component = ComponentTemplates.CreateFromTemplate(template, 0, 0);
            var placed = host.Vm.Canvas.AddComponent(component, template.Name, template.PdkSource);
            ShellComponentEditing.OpenEditorOrSettings(placed, component, host.Vm, null);
            Dispatcher.UIThread.RunJobs();
            var window = host.Window.OwnedWindows.OfType<NewComponentWindow>().Single();
            var editor = (NewComponentViewModel)window.DataContext!;
            var vm = editor.FdtdRun;
            vm.Mode.AvailableMemoryBytes = () => AmpleMemory;
            vm.RefreshRunEstimate();
            var prefix = bundled ? "siepic" : "nazca";
            var path = host.UserPdkStore.ResolveNamedPath(template.PdkSource);
            var before = File.Exists(path) ? File.ReadAllBytes(path) : null;
            await CheckJourney(window, vm, editor.SMatrixEntries, solver, prefix);
            editor.SMatrixEntries.Single().DimensionalityTag.ShouldBe("2D");
            editor.StatusText.ShouldContain("Save changes");
            if (before == null) File.Exists(path).ShouldBeFalse("an FDTD run must not fork a bundled PDK");
            else File.ReadAllBytes(path).ShouldBe(before, "the definition is committed only on Save changes");

            var retained = editor.SMatrixEntries.Single().MagnitudePreview;
            solver.Reset();
            vm.Mode.ModeIndex = 1;
            var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
            await solver.WaitForStartAsync(run);
            solver.Started.ShouldBeTrue();
            solver.Request!.Is3D.ShouldBeTrue();
            FindCancel(window, vm).Command!.Execute(null);
            await run.WaitAsync(TimeSpan.FromSeconds(5));
            solver.Cancelled.ShouldBeTrue();
            editor.SMatrixEntries.Single().MagnitudePreview.ShouldBe(retained);
            vm.FieldView.HasField.ShouldBeTrue("cancel must preserve the previous field and matrix");
            Snap(window, prefix + "-cancelled", "Cancellation preserves the previous result and field.");
            await editor.StopAsync();
            window.Close();
        }

        var settingsSolver = new ControlledSolver();
        var live = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var stored = new Dictionary<string, ComponentSMatrixData>();
        var settings = new ComponentSettingsDialogViewModel(Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: settingsSolver),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new()
            {
                Ports = new[] { new FdtdPort { Name = "o1" }, new FdtdPort { Name = "o2", X = 8 } },
                CaptureField = true
            }));
        settings.Configure("instance", "instance", "Placed component", stored, liveComponent: live);
        settings.FdtdRun.Mode.AvailableMemoryBytes = () => AmpleMemory;
        var dialog = new ComponentSettingsDialog { DataContext = settings };
        dialog.Show();
        await CheckJourney(dialog, settings.FdtdRun, settings.SMatrixEntries, settingsSolver, "settings");
        stored["instance"].Dimensionality.ShouldBe("2D");
        await settings.StopAsync();
        dialog.Close();
        WriteManifest();
    }

    private async Task CheckJourney(Window window, FdtdRunViewModel vm,
        IEnumerable<SMatrixEntryViewModel> entries, ControlledSolver solver, string prefix)
    {
        Dispatcher.UIThread.RunJobs();
        var panel = window.GetVisualDescendants().OfType<FdtdSimulationCard>().Single();
        panel.DataContext.ShouldBeSameAs(vm);
        window.GetVisualDescendants().OfType<FdtdResultsViewer>().Single().DataContext.ShouldBeSameAs(vm);
        vm.ShowModeSelector.ShouldBeTrue();
        vm.Mode.ModeIndex.ShouldBe(0);
        vm.Mode.RunEstimateText.ShouldNotBeNullOrWhiteSpace();
        var selector = panel.GetVisualDescendants().OfType<ListBox>().Single(c => ReferenceEquals(c.DataContext, vm));
        selector.IsEffectivelyVisible.ShouldBeTrue();
        var metrics = panel.FindControl<Border>("RunMetrics")!;
        metrics.IsEffectivelyVisible.ShouldBeTrue();
        ToolTip.GetTip(metrics).ShouldBe(vm.Mode.RunEstimateText);
        foreach (var metric in new[] { vm.Mode.RunTimeText, vm.Mode.MemoryText, vm.Mode.ResolutionText })
            metrics.GetVisualDescendants().OfType<TextBlock>().ShouldContain(t => t.Text == metric && t.IsEffectivelyVisible);
        panel.BringIntoView();
        Snap(window, prefix + "-2d", "The existing window shows the fast 2D mode and its estimated cost.");
        selector.SelectedIndex = 1;
        vm.Mode.ModeIndex.ShouldBe(1);
        vm.Mode.RunEstimateText.ShouldNotBeNullOrWhiteSpace();
        Snap(window, prefix + "-3d", "Selecting 3D updates the estimate before starting.");
        vm.Mode.AvailableMemoryBytes = () => 1;
        vm.RefreshRunEstimate();
        vm.Mode.IsRunEstimateBlocking.ShouldBeTrue();
        vm.RecalculateSMatrixCommand.CanExecute(null).ShouldBeFalse();
        Snap(window, prefix + "-blocked", "Insufficient memory blocks the run with an explanation.");
        vm.Mode.AvailableMemoryBytes = () => AmpleMemory;
        vm.Mode.ModeIndex = 0;
        var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
        run.IsCompleted.ShouldBeFalse("the UI stays responsive while the solver runs");
        await solver.WaitForStartAsync(run);
        solver.Started.ShouldBeTrue();
        solver.Request!.Is3D.ShouldBeFalse();
        solver.Request.CaptureField.ShouldBeTrue();
        FindCancel(window, vm).IsEffectivelyVisible.ShouldBeTrue();
        Snap(window, prefix + "-running", "The running solve shows progress and a visible cancel button.");
        solver.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        vm.FieldView.HasField.ShouldBeTrue();
        vm.FieldView.HasAnimation.ShouldBeTrue();
        entries.Single().DimensionalityTag.ShouldBe("2D");
        var field = window.GetVisualDescendants().OfType<FdtdFieldPanel>().Single();
        field.IsEffectivelyVisible.ShouldBeTrue();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        field.BringIntoView();
        Snap(window, prefix + "-field", "The completed 2D run displays its light field and animation controls.");
    }

    private static Button FindCancel(Window window, FdtdRunViewModel vm)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, vm.CancelRunCommand));
    }

    private static ComponentTemplate AddRawCodeDefinition(UiFlowTestHost host)
    {
        var draft = new PdkComponentDraft
        {
            Name = "User Nazca waveguide", WidthMicrometers = 8, HeightMicrometers = 1.5,
            RawCodeBackend = "nazca", RawCode = "import nazca as nd\ncomponent = nd.strt(length=8)",
            Pins = new() { new PhysicalPinDraft { Name = "o1" }, new PhysicalPinDraft { Name = "o2" } }
        };
        host.UserPdkStore.SaveToNamedPdk("User lab", new ProcessDefinition { Name = "Lab" }, draft, "nazca", null);
        host.Vm.LeftPanel.RegisterCreatedPdk(host.UserPdkStore.ResolveNamedPath("User lab"));
        return host.Vm.LeftPanel.AllTemplates.Single(t => t.Name == draft.Name);
    }

    private void Snap(Window window, string name, string caption)
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var dir = Path.Combine(root, "issue-1739");
        Directory.CreateDirectory(dir);
        var file = $"{_shots.Count + 1:00}-{name}.png";
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(dir, file));
        _shots.Add(new { file, caption });
    }

    private void WriteManifest()
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (!string.IsNullOrEmpty(root))
            File.WriteAllText(Path.Combine(root, "issue-1739", "manifest.json"),
                JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class ControlledSolver : IFdtdSMatrixService
    {
        private TaskCompletionSource<FdtdSMatrixResult> _completion = new();
        private TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Started { get; private set; }
        public bool Cancelled { get; private set; }
        public FdtdSMatrixRequest? Request { get; private set; }
        public Task<FdtdAvailability> CheckAvailabilityAsync(CancellationToken ct = default) =>
            Task.FromResult(FdtdAvailability.Available("ready"));
        public async Task<FdtdSMatrixResult> SolveAsync(FdtdSMatrixRequest request,
            IProgress<string>? progress = null, CancellationToken ct = default)
        {
            Started = true;
            Request = request;
            _started.TrySetResult();
            try { return await _completion.Task.WaitAsync(ct); }
            catch (OperationCanceledException) { Cancelled = true; throw; }
        }
        public async Task WaitForStartAsync(Task run)
        {
            await Task.WhenAny(_started.Task, run).WaitAsync(TimeSpan.FromSeconds(5));
            Started.ShouldBeTrue("the pre-flight must allow the solver to start");
        }
        public void Reset()
        {
            _completion = new();
            _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Started = Cancelled = false;
        }
        public void Complete() => _completion.SetResult(new FdtdSMatrixResult
        {
            Success = true, Ports = new[] { "o1", "o2" }, Wavelengths = new[] { 1.55 },
            Entries = new[] { new FdtdSEntry { Key = "o2@0,o1@0", Values = new[] { new Complex(0.9, 0) } } },
            Field = new FdtdFieldData
            {
                Width = 2, Height = 2, MaxX = 8, MaxY = 1.5, ExcitedPort = "o1", SourceLabel = "Mock Meep 2D",
                Wavelengths = new[] { 1.55 }, Intensity = new[] { new float[] { 0, 1, 0.1f, 0.8f } },
                Frames = new[] { new float[] { 0, 1, 0, -1 }, new float[] { 1, 0, -1, 0 } },
                FrameTimes = new[] { 0.0, 1.0 }, SnapshotComponent = "Ez"
            }
        });
    }
}
