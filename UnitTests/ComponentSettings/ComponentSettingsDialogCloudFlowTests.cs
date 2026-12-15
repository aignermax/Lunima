using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Solvers;
using CAP_Core.Components.Core;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

public class ComponentSettingsDialogCloudFlowTests : IDisposable
{
    private readonly string _prefsPath =
        Path.Combine(Path.GetTempPath(), $"prefs_{Guid.NewGuid():N}.json");

    // Status strings are localized; pin English so assertions are locale-independent (runner is de_DE).
    public ComponentSettingsDialogCloudFlowTests() =>
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);

    public void Dispose()
    {
        if (File.Exists(_prefsPath)) File.Delete(_prefsPath);
    }

    // Test double that is both a solver and a cost estimator, like Tidy3D.
    public abstract class CloudService : IFdtdSMatrixService, IFdtdCostEstimator
    {
        public abstract Task<FdtdSMatrixResult> SolveAsync(
            FdtdSMatrixRequest request, IProgress<string>? progress = null, CancellationToken ct = default);

        public abstract Task<FdtdAvailability> CheckAvailabilityAsync(CancellationToken ct = default);

        public abstract Task<FdtdCostEstimate> EstimateCostAsync(
            FdtdSMatrixRequest request, CancellationToken ct = default);
    }

    private static Func<Component, CancellationToken, Task<FdtdSMatrixRequest?>> FakeFactory() =>
        (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest
        {
            Ports = new[] { new FdtdPort { Name = "o1" }, new FdtdPort { Name = "o2" } },
        });

    private static FdtdSMatrixResult SuccessResult() => new()
    {
        Success = true,
        Is3D = true,
        Ports = new[] { "o1", "o2" },
        Wavelengths = new[] { 1.55 },
        Entries = new[]
        {
            new FdtdSEntry { Key = "o2@0,o1@0", Values = new[] { new Complex(0.95, 0.0) } },
            new FdtdSEntry { Key = "o1@0,o2@0", Values = new[] { new Complex(0.95, 0.0) } },
        },
        EnergySumPerInput = new Dictionary<string, double> { ["o1@0"] = 0.97 },
    };

    private static Mock<CloudService> ReadyCloudService()
    {
        var service = new Mock<CloudService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("Tidy3D ready"));
        service.Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new FdtdCostEstimate
               { Success = true, EstimatedCredits = 1.5, SimulationCount = 2 });
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(SuccessResult());
        return service;
    }

    private static (ComponentSettingsDialogViewModel Vm, Dictionary<string, ComponentSMatrixData> Store)
        NewDialog(IFdtdSMatrixService service, FdtdBackendSelectionViewModel? backendSelection = null)
    {
        var store = new Dictionary<string, ComponentSMatrixData>();
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(),
            createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service, backendSelection: backendSelection),
            fdtdRequestFactory: FakeFactory());
        vm.Configure("comp", "comp", "Comp", store,
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        return (vm, store);
    }

    private FdtdBackendSelectionViewModel NewSelection(
        IFdtdSMatrixService meep, IFdtdSMatrixService tidy3d) =>
        new(new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService>
            {
                [FdtdBackendType.MeepDocker] = meep,
                [FdtdBackendType.Tidy3D] = tidy3d,
            },
            new UserPreferencesService(_prefsPath)));

    /// <summary>Switching backends updates both mutually exclusive mode presentations.</summary>
    [Fact]
    public void BackendSwitch_UpdatesFixedModeAndSelector()
    {
        var meep = new Mock<IFdtdSMatrixService>();
        var selection = NewSelection(meep.Object, ReadyCloudService().Object);
        selection.SelectedBackend = FdtdBackendType.MeepDocker;
        var (vm, _) = NewDialog(meep.Object, selection);
        var changed = new List<string?>();
        vm.FdtdRun.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.FdtdRun.ShowModeSelector.ShouldBeTrue();
        vm.FdtdRun.ShowFixed3DMode.ShouldBeFalse();
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        vm.FdtdRun.ShowModeSelector.ShouldBeFalse();
        vm.FdtdRun.ShowFixed3DMode.ShouldBeTrue();
        changed.ShouldContain(nameof(vm.FdtdRun.ShowFixed3DMode));
        changed.Clear();
        selection.SelectedBackend = FdtdBackendType.MeepDocker;
        vm.FdtdRun.ShowModeSelector.ShouldBeTrue();
        vm.FdtdRun.ShowFixed3DMode.ShouldBeFalse();
        changed.ShouldContain(nameof(vm.FdtdRun.ShowFixed3DMode));
    }

    [Fact]
    public async Task PortWidthWarningSurvivesCostConfirmationAndSolve()
    {
        var service = ReadyCloudService();
        var request = ComponentFdtdRequestFactory.BuildFromPreview(new CAP_Core.Export.NazcaPreviewResult
        {
            Pins = [new() { Name = "o1", Angle = 180, Width = 0.5 }, new() { Name = "o2", X = 20, Width = 0.8 }],
            Polygons = [new() { Layer = 1, Vertices = [(0, -0.4), (20, -0.4), (20, 0.4), (0, 0.4)] }],
        }, ["o1", "o2"]);
        var warning = CAP.Avalonia.Services.PinGeometry.PinDiagnosticText.Format(request.PinDiagnostics.Single());
        var console = new CAP_Core.ErrorConsoleService();
        await using var vm = new ComponentSettingsDialogViewModel(
            global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), Mock.Of<IFileDialogService>(), console,
            createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object, errorConsole: console),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(request));
        vm.Configure("comp", "comp", "Comp", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
        vm.FdtdRun.SolverStatus.ShouldContain(warning);
        console.Entries.Count(e => e.Message == warning).ShouldBe(1);
        await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
        vm.FdtdRun.SolverStatus.ShouldContain(warning);
        console.Entries.Count(e => e.Message == warning).ShouldBe(1);
        service.Verify(s => s.SolveAsync(It.Is<FdtdSMatrixRequest>(r => r.Ports[1].Width == 0.8),
            It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Recalculate_WithCloudBackend_PausesForConfirmationWithoutSolving()
    {
        var service = ReadyCloudService();
        var (vm, store) = NewDialog(service.Object);

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
        vm.FdtdRun.Cloud.CloudCostText.ShouldContain("FlexCredits");
        vm.FdtdRun.Cloud.CloudCostText.ShouldContain("2 cloud simulation(s)");
        vm.FdtdRun.IsComputing.ShouldBeFalse();
        store.ShouldBeEmpty();
        service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
        // The recompute button stays disabled until the pending job is resolved.
        vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Recalculate_WhenEstimateFails_StillOffersSubmissionWithHonestText()
    {
        var service = ReadyCloudService();
        service.Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdCostEstimate.Fail("server unreachable"));
        var (vm, store) = NewDialog(service.Object);

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
        vm.FdtdRun.Cloud.CloudCostText.ShouldContain("server unreachable");

        // A failed estimate must never block submission.
        await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);

        store.ShouldContainKey("comp");
        service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmCloudSubmit_SolvesAndAppliesResult()
    {
        var service = ReadyCloudService();
        var (vm, store) = NewDialog(service.Object);
        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);

        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
        vm.FdtdRun.IsComputing.ShouldBeFalse();
        store.ShouldContainKey("comp");
        store["comp"].Wavelengths.ShouldContainKey("1550");
        vm.FdtdRun.SolverStatus.ShouldContain("FDTD done");
        service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelCloudSubmit_ResetsStateWithoutSolving()
    {
        var service = ReadyCloudService();
        var (vm, store) = NewDialog(service.Object);
        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.Cloud.CancelCloudSubmitCommand.Execute(null);

        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
        vm.FdtdRun.IsComputing.ShouldBeFalse();
        store.ShouldBeEmpty();
        vm.FdtdRun.SolverStatus.ShouldContain("no credits");
        service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
        // The recompute button is usable again after dismissing.
        vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Recalculate_WhenCloudBackendUnavailable_ExplainsAndNeverEstimates()
    {
        var service = ReadyCloudService();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Unavailable(
                   "No Tidy3D API key configured. Enter it in Settings → Tidy3D Cloud."));
        var (vm, store) = NewDialog(service.Object);

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.SolverStatus.ShouldContain("Tidy3D Cloud");
        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
        store.ShouldBeEmpty();
        service.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Recalculate_WithBackendSelection_RoutesThroughSelectedBackend()
    {
        var meep = new Mock<IFdtdSMatrixService>();
        var tidy3d = ReadyCloudService();
        var selection = NewSelection(meep.Object, tidy3d.Object);
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        var (vm, store) = NewDialog(meep.Object, selection);

        vm.FdtdRun.RecalculateButtonLabel.ShouldContain("Tidy3D");
        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
        await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);

        store.ShouldContainKey("comp");
        store["comp"].SourceNote.ShouldBe("FDTD Tidy3D 3D");
        store["comp"].Dimensionality.ShouldBe("3D");
        vm.SMatrixEntries.ShouldAllBe(e => e.DimensionalityTag == "3D");
        tidy3d.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        meep.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Tidy3dWithoutKey_DisablesRunAndShowsHint_UntilFixed()
    {
        var meep = new Mock<IFdtdSMatrixService>();
        var tidy3d = ReadyCloudService();
        tidy3d.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
              .ReturnsAsync(FdtdAvailability.Unavailable(
                  "No Tidy3D API key configured. Enter it in Settings → Tidy3D Cloud.",
                  FdtdUnavailableReason.MissingApiKey));
        var selection = NewSelection(meep.Object, tidy3d.Object);
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        var (vm, _) = NewDialog(meep.Object, selection);

        await vm.FdtdRun.RefreshBackendAvailabilityAsync();

        vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeFalse();
        selection.AvailabilityHint.ShouldContain("API key");
        selection.ShowMissingKeyLink.ShouldBeTrue();
        vm.FdtdRun.ShowFixed3DMode.ShouldBeTrue();
        vm.FdtdRun.ShowModeSelector.ShouldBeFalse();

        // Key entered → the backend reports ready → the button comes back.
        tidy3d.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
              .ReturnsAsync(FdtdAvailability.Available("Tidy3D ready"));
        await vm.FdtdRun.RefreshBackendAvailabilityAsync();

        vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeTrue();
        selection.AvailabilityHint.ShouldBeEmpty();
    }

    [Fact]
    public async Task Recalculate_WithBackendSelection_MeepUnavailable_DoesNotEstimate()
    {
        var meep = new Mock<IFdtdSMatrixService>();
        meep.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Unavailable("Docker is not running."));
        var tidy3d = ReadyCloudService();
        var selection = NewSelection(meep.Object, tidy3d.Object);
        var (vm, store) = NewDialog(meep.Object, selection);

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.SolverStatus.ShouldContain("Docker");
        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
        store.ShouldBeEmpty();
        tidy3d.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GuidedSetupSuccess_ClearsUnavailableState_AndSolves()
    {
        var meep = new Mock<IFdtdSMatrixService>();
        meep.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Unavailable(
                "Engine isn't running.", FdtdUnavailableReason.EngineNotRunning));
        meep.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SuccessResult());
        var setupDialog = new Mock<IDockerSetupDialogService>();
        setupDialog.Setup(d => d.ShowAsync(
                It.IsAny<FdtdAvailability>(),
                It.IsAny<Func<CancellationToken, Task<FdtdAvailability>>>()))
            .ReturnsAsync(true);
        var selection = NewSelection(meep.Object, ReadyCloudService().Object);
        var store = new Dictionary<string, ComponentSMatrixData>();
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(),
            createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: meep.Object, backendSelection: selection, dockerSetupDialog: setupDialog.Object),
            fdtdRequestFactory: FakeFactory());
        vm.Configure("comp", "comp", "Comp", store,
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        store.ShouldContainKey("comp");
        selection.IsCurrentBackendUnavailable.ShouldBeFalse();
        vm.FdtdRun.RecalculateSMatrixCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Recalculate_WithCloudBackend_GatesLoadFromFile_UntilThePendingRunIsResolved()
    {
        // Importing a file mid-confirmation would replace the stored matrix
        // underneath the pending cloud submit — gate it like the recompute button.
        var service = ReadyCloudService();
        var (vm, _) = NewDialog(service.Object);
        vm.LoadFromFileCommand.CanExecute(null).ShouldBeTrue();

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();
        vm.LoadFromFileCommand.CanExecute(null).ShouldBeFalse();

        vm.FdtdRun.Cloud.CancelCloudSubmitCommand.Execute(null);
        vm.LoadFromFileCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task ConfirmCloudSubmit_NamesTheEstimateTimeBackend_InTheProvenanceNote()
    {
        // The estimate captured Tidy3D; switching the shared registry to Meep before
        // confirming must not relabel the stored note — the run still went to Tidy3D.
        var meep = new Mock<IFdtdSMatrixService>();
        meep.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        var tidy3d = ReadyCloudService();
        var selection = NewSelection(meep.Object, tidy3d.Object);
        selection.SelectedBackend = FdtdBackendType.Tidy3D;
        var (vm, store) = NewDialog(meep.Object, selection);

        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
        vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue();

        selection.SelectedBackend = FdtdBackendType.MeepDocker; // switched AFTER the estimate
        await vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);

        store.ShouldContainKey("comp");
        store["comp"].SourceNote.ShouldBe("FDTD Tidy3D 3D");
        store["comp"].Dimensionality.ShouldBe("3D");
        vm.SMatrixEntries.ShouldAllBe(e => e.DimensionalityTag == "3D");
    }

    [Fact]
    public async Task ConfirmCloudSubmit_WhenCancelled_SaysTheCloudJobMayStillBeBilling()
    {
        // Cancelling the local WAIT does not cancel an already submitted cloud job —
        // the user must hear "may still be running and billing", not a clean cancel.
        var service = ReadyCloudService();
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns<FdtdSMatrixRequest, IProgress<string>?, CancellationToken>(async (_, _, ct) =>
               {
                   await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                   return SuccessResult();
               });
        var (vm, _) = NewDialog(service.Object);
        await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

        var confirm = vm.FdtdRun.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
        vm.FdtdRun.CancelRecalculate();
        await confirm;

        vm.FdtdRun.SolverStatus.ShouldBe(LocalizationService.Instance.Translate("CompSettings.RecomputeCancelledCloud"));
    }
}
