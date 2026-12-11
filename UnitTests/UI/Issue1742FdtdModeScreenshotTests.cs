using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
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
    /// <summary>The fixed cloud mode remains visible when switching backends in an open dialog.</summary>
    [AvaloniaFact]
    public void BackendSwitch_ShowsCorrectModeLine()
    {
        var previousLanguage = LocalizationService.Instance.ActiveLanguageCode;
        var preferencesPath = Path.Combine(Path.GetTempPath(), $"fdtd-mode-{Guid.NewGuid():N}.json");
        var meep = new Mock<IFdtdSMatrixService>();
        var cloud = new Mock<IFdtdSMatrixService>();
        cloud.As<IFdtdCostEstimator>();
        foreach (var service in new[] { meep, cloud })
            service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(FdtdAvailability.Available("ready"));
        var selection = new FdtdBackendSelectionViewModel(new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService>
            {
                [FdtdBackendType.MeepDocker] = meep.Object,
                [FdtdBackendType.Tidy3D] = cloud.Object,
            }, new UserPreferencesService(preferencesPath)));
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), fdtdService: meep.Object,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(null),
            backendSelection: selection);
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("waveguide", "waveguide", "Waveguide", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        var dialog = new ComponentSettingsDialog { DataContext = vm, Width = 680, Height = 760 };
        try
        {
            LocalizationService.Instance.SetLanguage("de");
            dialog.Show();
            var fixedLine = dialog.FindControl<StackPanel>("Fixed3DModeLine")!;
            var selector = dialog.FindControl<StackPanel>("ModeSelectorPanel")!;
            foreach (var backend in new[] { FdtdBackendType.Tidy3D, FdtdBackendType.MeepDocker, FdtdBackendType.Tidy3D })
            {
                selection.SelectedBackend = backend;
                Dispatcher.UIThread.RunJobs();
                var isCloud = backend == FdtdBackendType.Tidy3D;
                fixedLine.IsVisible.ShouldBe(isCloud);
                selector.IsVisible.ShouldBe(!isCloud);
                if (isCloud)
                {
                    fixedLine.Children.OfType<TextBlock>().Last().Text.ShouldBe("3D (Tidy3D rechnet immer in 3D)");
                    ToolTip.GetTip(fixedLine)!.ToString()!.ShouldContain("FlexCredits");
                }
                Capture(dialog, isCloud ? "tidy3d" : "meep");
            }
        }
        finally
        {
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage(previousLanguage);
            if (File.Exists(preferencesPath)) File.Delete(preferencesPath);
        }
    }

    private static void Capture(ComponentSettingsDialog dialog, string backend)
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
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, $"{backend}.png")).Length.ShouldBeGreaterThan(0);
    }
}
