using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.Solvers;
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

/// <summary>Fixture-only walkthrough in the existing run panel; no live solver.</summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1756Tidy3dFieldScreenshotTests
{
    [AvaloniaFact]
    public async Task ExistingRunPanel_FieldThenUnavailable_ClearsOldEvidence()
    {
        var result = Tidy3dFieldPipelineTests.Parse();
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("Fixture backend"));
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(() => result);
        service.As<IFdtdCostEstimator>().Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FdtdCostEstimate { Success = true, EstimatedCredits = 5, SimulationCount = 2 });
        var preferencesPath = Path.Combine(Path.GetTempPath(), "tidy3d-prefs-" + Guid.NewGuid().ToString("N") + ".json");
        using var selection = new FdtdBackendSelectionViewModel(new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService> { [FdtdBackendType.Tidy3D] = service.Object },
            new UserPreferencesService(preferencesPath)));
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        var directory = Path.Combine(Path.GetTempPath(), "tidy3d-shots-" + Guid.NewGuid().ToString("N"));
        var store = new FdtdFieldStore(directory);
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object, backendSelection: selection, fieldStore: store),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest()));
        vm.Configure("straight", "straight", "Tidy3D field — synthetic fixture", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        try
        {
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
            vm.FdtdRun.Cloud.CloudCostText.ShouldContain("5");
            service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            Capture(vm, "00-credit-confirmation.png");
            await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasField.ShouldBeTrue();
            vm.FdtdRun.FieldView.IsUnavailable.ShouldBeFalse();
            vm.FdtdRun.FieldView.SelectedWavelengthIndex = 0;
            Capture(vm, "01-field-1500nm.png");
            vm.FdtdRun.FieldView.SelectedWavelengthIndex = 1;
            Capture(vm, "02-field-1600nm.png");

            var json = JsonNode.Parse(Tidy3dFieldPipelineTests.Fixture)!;
            json.AsObject().Remove("field");
            json["field_error"] = "Synthetic field extraction failure";
            result = Tidy3dFieldPipelineTests.Parse(json.ToJsonString());
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasField.ShouldBeFalse();
            vm.FdtdRun.FieldView.IsUnavailable.ShouldBeTrue();
            vm.FdtdRun.FieldView.HasPowerCheck.ShouldBeFalse();
            vm.FdtdRun.FieldView.CurrentImage.ShouldBeNull();
            Directory.GetFiles(directory).ShouldBeEmpty();
            Capture(vm, "03-field-unavailable.png");
            WriteManifest();
        }
        finally
        {
            await vm.StopAsync();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            if (File.Exists(preferencesPath)) File.Delete(preferencesPath);
        }
    }

    private static void Capture(ComponentSettingsDialogViewModel vm, string name)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1756");
        Directory.CreateDirectory(directory);
        var window = new Window
        {
            Width = 760, Height = 1050,
            Content = new ScrollViewer { Content = new FdtdRunPanel { DataContext = vm.FdtdRun, Margin = new(24) } }
        };
        window.Show();
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, name));
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static void WriteManifest()
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        File.WriteAllText(Path.Combine(root, "issue-1756", "manifest.json"), JsonSerializer.Serialize(new[]
        {
            new { file = "00-credit-confirmation.png", caption = "The existing confirmation shows the estimate including field monitoring, using a fixture backend." },
            new { file = "01-field-1500nm.png", caption = "Synthetic Tidy3D field at 1500 nm with mode-power consistency check." },
            new { file = "02-field-1600nm.png", caption = "Selecting 1600 nm changes the heat map; time data remains absent." },
            new { file = "03-field-unavailable.png", caption = "Optional field extraction failed while the S-parameters remain usable." }
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
