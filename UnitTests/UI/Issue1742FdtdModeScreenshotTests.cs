using System.Text.Json;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.Views.Shell;
using UnitTests.UI.Flows;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Solvers;
using CAP.Avalonia.Views;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>Checks the actual mode bindings and optionally captures both backends without running solvers.</summary>
[Collection("LocalizationSingleton")]
[Trait("Category", "UiScreenshots")]
public class Issue1742FdtdModeScreenshotTests
{
    /// <summary>Both hosts keep the fixed cloud mode and restore the editable local mode when switching backends.</summary>
    [AvaloniaFact]
    public async Task BackendSwitch_ShowsCorrectModeLine()
    {
        var previousLanguage = LocalizationService.Instance.ActiveLanguageCode;
        var preferencesPath = Path.Combine(Path.GetTempPath(), $"fdtd-mode-{Guid.NewGuid():N}.json");
        var meep = new Mock<IFdtdSMatrixService>();
        var cloud = new Mock<IFdtdSMatrixService>();
        cloud.As<IFdtdCostEstimator>();
        foreach (var service in new[] { meep, cloud })
            service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(FdtdAvailability.Available("ready"));
        var registry = new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService>
            {
                [FdtdBackendType.MeepDocker] = meep.Object,
                [FdtdBackendType.Tidy3D] = cloud.Object,
            }, new UserPreferencesService(preferencesPath));
        using var selection = new FdtdBackendSelectionViewModel(registry);
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: meep.Object, backendSelection: selection),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(null));
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("waveguide", "waveguide", "Waveguide", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        var dialog = new ComponentSettingsDialog { DataContext = vm, Width = 680, Height = 760 };
        try
        {
            LocalizationService.Instance.SetLanguage("de");
            dialog.Show();
            CheckJourney(dialog, vm.FdtdRun, selection, "settings");
            using var host = new UiFlowTestHost(fdtd: meep.Object, fdtdRegistry: registry);
            LocalizationService.Instance.SetLanguage("de");
            var template = host.Vm.LeftPanel.AllTemplates.Single(t => t.Name == "Y-Branch 1550");
            var componentToEdit = ComponentTemplates.CreateFromTemplate(template, 0, 0);
            var placed = host.Vm.Canvas.AddComponent(componentToEdit, template.Name, template.PdkSource);
            ShellComponentEditing.OpenEditorOrSettings(placed, componentToEdit, host.Vm, null);
            Dispatcher.UIThread.RunJobs();
            var window = host.Window.OwnedWindows.OfType<NewComponentWindow>().Single();
            window.Width = 740;
            window.Height = 1000;
            var editor = (NewComponentViewModel)window.DataContext!;
            try
            {
                CheckJourney(window, editor.FdtdRun, editor.FdtdRun.BackendSelection!, "definition");
            }
            finally { await editor.StopAsync(); window.Close(); }
            WriteManifest();
        }
        finally
        {
            await vm.StopAsync();
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage(previousLanguage);
            if (File.Exists(preferencesPath)) File.Delete(preferencesPath);
        }
    }

    private readonly List<object> _shots = new();

    private void CheckJourney(Window window, FdtdRunViewModel vm,
        FdtdBackendSelectionViewModel selection, string host)
    {
        var panel = window.GetVisualDescendants().OfType<FdtdRunPanel>().Single();
        panel.DataContext.ShouldBeSameAs(vm);
        var fixedLine = panel.FindControl<StackPanel>("Fixed3DModeLine")!;
        var selector = panel.FindControl<StackPanel>("ModeSelectorPanel")!;
        var combo = selector.GetVisualDescendants().OfType<ComboBox>().Single();
        foreach (var backend in new[] { FdtdBackendType.Tidy3D, FdtdBackendType.MeepDocker, FdtdBackendType.Tidy3D })
        {
            selection.BackendItems.Single(i => i.Backend == backend).SelectCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var isCloud = backend == FdtdBackendType.Tidy3D;
            fixedLine.IsEffectivelyVisible.ShouldBe(isCloud);
            selector.IsEffectivelyVisible.ShouldBe(!isCloud);
            if (isCloud)
            {
                fixedLine.Children.OfType<TextBlock>().Last().Text.ShouldBe("3D (Tidy3D rechnet immer in 3D)");
                ToolTip.GetTip(fixedLine)!.ToString()!.ShouldContain("FlexCredits");
                vm.Mode.RunEstimateText.ShouldBeEmpty();
            }
            else
            {
                combo.IsEnabled.ShouldBeTrue();
                combo.SelectedIndex = 1;
                vm.Mode.Is3DMode.ShouldBeTrue();
                vm.Mode.RunEstimateText.ShouldNotBeNullOrWhiteSpace();
                combo.SelectedIndex = 0;
                vm.Mode.Is3DMode.ShouldBeFalse();
            }
            panel.BringIntoView();
            Capture(window, $"{host}-{(isCloud ? "tidy3d" : "meep")}",
                isCloud ? $"The {host} host shows Tidy3D as fixed 3D." : $"The {host} host restores Meep's editable mode and estimate.");
        }
    }

    private void Capture(Window dialog, string name, string caption)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1742");
        Directory.CreateDirectory(directory);
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        using var bitmap = dialog.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = $"{_shots.Count + 1:00}-{name}.png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }

    private void WriteManifest()
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (!string.IsNullOrEmpty(root))
            File.WriteAllText(Path.Combine(root, "issue-1742", "manifest.json"),
                JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
    }
}
