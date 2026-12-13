using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FdtdRun;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Solvers;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using UnitTests.UI.Flows;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The two-pane FDTD component windows: inspector cards on the left, the light-field viewer on
/// the right. Walks the instance dialog (empty, running, 2D field, zoom, 3D, minimum size, cloud
/// confirmation, German and Japanese) and the definition editor (Nazca, gdsfactory SiEPIC, minimum
/// size), checks visibility and that nothing is cut off, and captures PNGs under UI_SHOT_DIR.
/// </summary>
[Collection("LocalizationSingleton")]
[Trait("Category", "UiScreenshots")]
public class FdtdWindowRedesignScreenshotTests
{
    private readonly FdtdWindowShotFixtures _shots = new();

    [AvaloniaFact]
    public async Task InstanceDialog_FromEmptyToZoomed3DResult()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        var solver = new FdtdWindowShotFixtures.GatedSolver();
        var vm = FdtdWindowShotFixtures.InstanceDialog(host => new FdtdRunViewModel(host, fdtdService: solver));
        var dialog = new ComponentSettingsDialog { DataContext = vm };
        dialog.Show();
        try
        {
            FdtdWindowShotFixtures.Pump();
            var empty = dialog.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EmptyState");
            empty.IsEffectivelyVisible.ShouldBeTrue();
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            _shots.Capture(dialog, "01-instance-no-result", "Before the first run: S-matrix and simulation cards, an empty viewer that says what to do.");

            var run = vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            run.IsCompleted.ShouldBeFalse("the solve runs off the UI thread");
            Running(dialog).IsEffectivelyVisible.ShouldBeTrue();
            _shots.Capture(dialog, "02-instance-running", "While solving, progress and Cancel replace the run buttons.");
            solver.Complete(is3D: false);
            await run.WaitAsync(TimeSpan.FromSeconds(10));
            FdtdWindowShotFixtures.Pump();
            empty.IsEffectivelyVisible.ShouldBeFalse();
            dialog.GetVisualDescendants().OfType<FdtdFieldPanel>().Single().IsEffectivelyVisible.ShouldBeTrue();
            vm.SMatrixEntries.ShouldNotBeEmpty();
            vm.SMatrixEntries.ShouldAllBe(e => e.DimensionalityTag == "2D");
            vm.EffectiveSource.Text.ShouldBe("FDTD 2D");
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            FdtdWindowShotFixtures.AssertRunActionPinned(dialog);
            _shots.Capture(dialog, "03-instance-2d-field", "A 2D result fills the viewer: field, setup overlay, legend, zoom and notes.");

            vm.FdtdRun.FieldView.Viewport.ZoomAt(430, 250, 3);
            vm.FdtdRun.FieldView.Viewport.IsZoomed.ShouldBeTrue();
            _shots.Capture(dialog, "04-instance-zoomed", "Zoomed to 300 % at the bend; outline and setup scale with the field.");

            vm.FdtdRun.FieldView.Viewport.Reset();
            vm.FdtdRun.FieldView.DisplayModeIndex = 1;
            vm.FdtdRun.FieldView.StepFrameCommand.Execute(null);
            vm.FdtdRun.FieldView.FrameIndex = 6;
            FdtdWindowShotFixtures.Pump();
            vm.FdtdRun.FieldView.FrameText.ShouldContain("ps");
            var toolbar = dialog.GetVisualDescendants().OfType<FieldViewerToolbar>().Single();
            toolbar.GetVisualDescendants().OfType<Slider>().Single().IsEffectivelyVisible.ShouldBeTrue("recorded frames can be sought");
            toolbar.GetVisualDescendants().OfType<Button>()
                .Single(b => ReferenceEquals(b.Command, vm.FdtdRun.FieldView.StepFrameCommand)).IsEffectivelyVisible.ShouldBeTrue();
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            _shots.Capture(dialog, "04b-instance-animation", "Time playback: play, step and seek in the toolbar; frame time and sampling note in the legend.");
            vm.FdtdRun.FieldView.DisplayModeIndex = 0;

            vm.FdtdRun.Mode.ModeIndex = 1;
            run = vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            solver.Complete(is3D: true);
            await run.WaitAsync(TimeSpan.FromSeconds(10));
            FdtdWindowShotFixtures.Pump();
            vm.FdtdRun.FieldView.Viewport.IsZoomed.ShouldBeFalse("a new field starts fitted");
            var tabs = dialog.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "ResultTabs");
            tabs.IsEffectivelyVisible.ShouldBeTrue();
            _shots.Capture(dialog, "05-instance-3d-result", "A 3D result tags the matrix 3D and offers a 3D tab next to the light field.");
            tabs.SelectedIndex = 1;
            FdtdWindowShotFixtures.Pump();
            var volume = dialog.GetVisualDescendants().OfType<FdtdVolumePanel>().Single();
            volume.IsEffectivelyVisible.ShouldBeTrue();
            volume.GetVisualDescendants().OfType<ComboBox>().First().SelectedIndex.ShouldBe(0, "the component list, bound before the 3D run, shows |E|²");
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            _shots.Capture(dialog, "06-instance-3d-view", "The 3D tab: an axis slice beside the rotatable volume, exports below.");
            tabs.SelectedIndex = 0;

            dialog.Width = dialog.MinWidth;
            dialog.Height = dialog.MinHeight;
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            FdtdWindowShotFixtures.AssertRunActionPinned(dialog);
            _shots.Capture(dialog, "09-instance-min-size", "Minimum size 900 × 600: the inspector scrolls above the pinned Run bar; the viewer keeps its overlays.");
        }
        finally
        {
            await vm.StopAsync();
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage(previous);
            _shots.WriteManifest("instance");
        }
    }

    [AvaloniaFact]
    public async Task InstanceDialog_InGermanAndJapanese_FitsDownToMinimumSize()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            foreach (var (language, name) in new[] { ("de", "07-instance-de"), ("ja", "08-instance-ja") })
            {
                LocalizationService.Instance.SetLanguage(language);
                var solver = new FdtdWindowShotFixtures.GatedSolver();
                var vm = FdtdWindowShotFixtures.InstanceDialog(host => new FdtdRunViewModel(host, fdtdService: solver));
                var dialog = new ComponentSettingsDialog { DataContext = vm };
                dialog.Show();
                try
                {
                    var run = vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
                    solver.Complete(is3D: false);
                    await run.WaitAsync(TimeSpan.FromSeconds(10));
                    FdtdWindowShotFixtures.AssertNothingClipped(dialog);
                    _shots.Capture(dialog, name, $"A 2D result with the UI in '{language}'.");
                    dialog.Width = dialog.MinWidth;
                    dialog.Height = dialog.MinHeight;
                    FdtdWindowShotFixtures.AssertNothingClipped(dialog);
                }
                finally
                {
                    await vm.StopAsync();
                    dialog.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            }
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
            _shots.WriteManifest("languages");
        }
    }

    [AvaloniaFact]
    public async Task InstanceDialog_CloudRunAsksInline()
    {
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>())).ReturnsAsync(FdtdAvailability.Available("ready"));
        service.As<IFdtdCostEstimator>().Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FdtdCostEstimate { Success = true, EstimatedCredits = 4.2, SimulationCount = 2 });
        var preferences = Path.Combine(Path.GetTempPath(), $"fdtd-redesign-{Guid.NewGuid():N}.json");
        using var selection = new FdtdBackendSelectionViewModel(new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService> { [FdtdBackendType.Tidy3D] = service.Object },
            new UserPreferencesService(preferences)));
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        var vm = FdtdWindowShotFixtures.InstanceDialog(host => new FdtdRunViewModel(host, fdtdService: service.Object, backendSelection: selection),
            new[] { new FdtdPortWidthWarning("out", 0.5) });
        var dialog = new ComponentSettingsDialog { DataContext = vm };
        dialog.Show();
        try
        {
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
            FdtdWindowShotFixtures.Pump();
            var bar = dialog.GetVisualDescendants().OfType<FdtdRunActionBar>().Single();
            bar.FindControl<global::Avalonia.Controls.Grid>("RunActions")!.IsEffectivelyVisible.ShouldBeFalse("the confirmation takes the place of the run buttons");
            vm.FdtdRun.SolverStatus.ShouldContain("'out'");
            bar.GetVisualDescendants().OfType<SelectableTextBlock>()
                .ShouldContain(t => t.Text == vm.FdtdRun.SolverStatus && t.IsEffectivelyVisible, "the fallback port width is not lost");
            bar.GetVisualDescendants().OfType<Button>()
                .Single(b => ReferenceEquals(b.Command, vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand)).IsEffectivelyVisible.ShouldBeTrue();
            dialog.OwnedWindows.ShouldBeEmpty("no modal dialog interrupts the run");
            FdtdWindowShotFixtures.AssertNothingClipped(dialog);
            _shots.Capture(dialog, "10-instance-cloud-confirm", "Tidy3D: the credit estimate is confirmed inline in the sticky action bar, not in a modal dialog; a fallback port width is reported above it.");
            vm.FdtdRun.Cloud.CancelCloudSubmitCommand.Execute(null);
        }
        finally
        {
            await vm.StopAsync();
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            if (File.Exists(preferences)) File.Delete(preferences);
            _shots.WriteManifest("cloud");
        }
    }

    [AvaloniaFact]
    public async Task DefinitionEditor_NazcaAndSiEPIC()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        var solver = new FdtdWindowShotFixtures.GatedSolver { Ports = ("o1", "o2") };
        using var host = new UiFlowTestHost(fdtd: solver);
        LocalizationService.Instance.SetLanguage("en");
        try
        {
            foreach (var (template, name) in new[] { (AddNazcaDefinition(host), "11-editor-nazca-field"),
                         (host.Vm.LeftPanel.AllTemplates.Single(t => t.Name == "Y-Branch 1550"), "12-editor-siepic-gdsfactory") })
            {
                var component = ComponentTemplates.CreateFromTemplate(template, 0, 0);
                var placed = host.Vm.Canvas.AddComponent(component, template.Name, template.PdkSource);
                ShellComponentEditing.OpenEditorOrSettings(placed, component, host.Vm, null);
                Dispatcher.UIThread.RunJobs();
                var window = host.Window.OwnedWindows.OfType<NewComponentWindow>().Single();
                var editor = (NewComponentViewModel)window.DataContext!;
                try
                {
                    editor.FdtdRun.Mode.AvailableMemoryBytes = () => 64L << 30;
                    editor.FdtdRun.RefreshRunEstimate();
                    var run = editor.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
                    solver.Complete(is3D: false);
                    await run.WaitAsync(TimeSpan.FromSeconds(10));
                    FdtdWindowShotFixtures.Pump();
                    window.GetVisualDescendants().OfType<FdtdFieldPanel>().Single().IsEffectivelyVisible.ShouldBeTrue();
                    window.GetVisualDescendants().OfType<Button>()
                        .Single(b => ReferenceEquals(b.Command, editor.SaveCommand)).IsEffectivelyVisible.ShouldBeTrue();
                    FdtdWindowShotFixtures.AssertNothingClipped(window);
                    FdtdWindowShotFixtures.AssertRunActionPinned(window);
                    _shots.Capture(window, name, "Definition editor: code fills the inspector, the run's light field fills the viewer.");
                    if (name.Contains("nazca"))
                    {
                        window.Width = window.MinWidth;
                        window.Height = window.MinHeight;
                        FdtdWindowShotFixtures.AssertNothingClipped(window);
                        FdtdWindowShotFixtures.AssertRunActionPinned(window);
                        _shots.Capture(window, "13-editor-min-size", "Editor at its minimum size 960 × 640.");
                    }
                }
                finally { await editor.StopAsync(); window.Close(); Dispatcher.UIThread.RunJobs(); }
            }
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
            _shots.WriteManifest("editor");
        }
    }

    private static global::Avalonia.Controls.Grid Running(Window window)
    {
        FdtdWindowShotFixtures.Pump();
        return window.GetVisualDescendants().OfType<FdtdRunActionBar>().Single().FindControl<global::Avalonia.Controls.Grid>("RunProgressRow")!;
    }

    private static ComponentTemplate AddNazcaDefinition(UiFlowTestHost host)
    {
        var draft = new PdkComponentDraft
        {
            Name = "Bend 90 R2 (Nazca)", WidthMicrometers = 6, HeightMicrometers = 6,
            RawCodeBackend = "nazca",
            RawCode = "import nazca as nd\n\n# 90° bend, radius 2 µm, 0.5 µm wide\nwg = nd.interconnects.Interconnect(width=0.5, radius=2)\n"
                      + "with nd.Cell(name=\"bend90\") as component:\n    wg.strt(length=2).put(0, 0)\n    wg.bend(angle=90).put()\n    wg.strt(length=2).put()\n",
            Pins = new() { new PhysicalPinDraft { Name = "o1" }, new PhysicalPinDraft { Name = "o2" } }
        };
        host.UserPdkStore.SaveToNamedPdk("User lab", new ProcessDefinition { Name = "Lab SiN 400" }, draft, "nazca", null);
        host.Vm.LeftPanel.RegisterCreatedPdk(host.UserPdkStore.ResolveNamedPath("User lab"));
        return host.Vm.LeftPanel.AllTemplates.Single(t => t.Name == draft.Name);
    }
}
