using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.Setup;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.Setup;

[Collection("LocalizationSingleton")]
public class FdtdSetupCommandTests
{
    internal static ComponentSettingsDialogViewModel Create(Mock<IFdtdSMatrixService> service,
        CAP.Avalonia.ViewModels.Solvers.FdtdBackendSelectionViewModel? selection = null,
        Action? whileBuildingRequest = null)
    {
        var field = FieldView.SyntheticFieldFactory.Bend();
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object, backendSelection: selection),
            fdtdRequestFactory: (_, _) =>
            {
                whileBuildingRequest?.Invoke();
                return Task.FromResult<FdtdSMatrixRequest?>(new()
                {
                    Polygons = field.Outline,
                    Ports = new[] { new FdtdPort { Name = "o1", X = 0, Y = 0, Orientation = 180, Width = .5 },
                        new FdtdPort { Name = "o2", X = 2, Y = 2, Orientation = 90, Width = .5 } },
                });
            });
        vm.Configure("comp", "comp", "Comp", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        return vm;
    }

    [Fact]
    public async Task Preview_ReturnsAsynchronouslyAndCancellationDoesNotPublish()
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (FdtdSMatrixRequest _, CancellationToken ct) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup() };
            });
        var vm = Create(service);
        try
        {
            var task = vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            task.IsCompleted.ShouldBeFalse();
            vm.FdtdRun.IsComputing.ShouldBeTrue();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.FdtdRun.CancelRunCommand.Execute(null);
            await task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.FdtdRun.IsComputing.ShouldBeFalse();
            vm.FdtdRun.FieldView.HasContent.ShouldBeFalse();
        }
        finally { await vm.StopAsync(); }
    }

    [Fact]
    public async Task CloudPreview_NeedsNoAvailabilityOrCostCheckAndPublishesOnCallerContext()
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        service.As<IFdtdCostEstimator>();
        service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup("tidy3d") });
        var vm = Create(service);
        try
        {
            await vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasSetup.ShouldBeTrue();
            vm.FdtdRun.FieldView.HasField.ShouldBeFalse();
            vm.FdtdRun.FieldView.ShowSetup.ShouldBeTrue();
            vm.FdtdRun.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
            vm.SMatrixEntries.ShouldBeEmpty();
        }
        finally { await vm.StopAsync(); }
    }

    [Fact]
    public async Task RequestBuildThatRefreshesTheEstimate_StillPublishesThePreview()
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup() });
        ComponentSettingsDialogViewModel? vm = null;
        // The definition editor re-renders edited Nazca code while the request is built.
        vm = Create(service, whileBuildingRequest: () => vm!.FdtdRun.RefreshRunEstimate());
        try
        {
            await vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasSetup.ShouldBeTrue();
            vm.FdtdRun.FieldView.HasContent.ShouldBeTrue();
        }
        finally { await vm.StopAsync(); }
    }

    [Fact]
    public async Task ChangedConfiguration_DiscardsPendingPreviewAndLeavesNoBusyStatus()
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<FdtdSMatrixResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .Returns((FdtdSMatrixRequest _, CancellationToken _) => { started.SetResult(); return result.Task; });
        var vm = Create(service);
        try
        {
            var task = vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var busyStatus = vm.FdtdRun.SolverStatus;
            vm.FdtdRun.Mode.Is3DMode = true;
            result.SetResult(new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup() });
            await task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.FdtdRun.FieldView.HasContent.ShouldBeFalse();
            vm.FdtdRun.IsComputing.ShouldBeFalse();
            vm.FdtdRun.SolverStatus.ShouldNotBe(busyStatus);
        }
        finally { await vm.StopAsync(); }
    }

    [Fact]
    public async Task ModeChange_InvalidatesPreviewAndNextBuildUsesNewMode()
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        var preview = service.As<IFdtdSetupService>();
        preview.Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((FdtdSMatrixRequest r, CancellationToken _) => new FdtdSMatrixResult
            { Success = true, Setup = FdtdSetupTests.Setup(r.Is3D ? "meep3d" : "meep") });
        var vm = Create(service);
        try
        {
            await vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasSetup.ShouldBeTrue();
            vm.FdtdRun.Mode.Is3DMode = true;
            vm.FdtdRun.FieldView.HasSetup.ShouldBeFalse();
            await vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.Setup!.Is3D.ShouldBeTrue();
            preview.Verify(s => s.PreviewSetupAsync(It.Is<FdtdSMatrixRequest>(r => r.Is3D && r.Resolution == 32),
                It.IsAny<CancellationToken>()), Times.Once);
        }
        finally { await vm.StopAsync(); }
    }
}
