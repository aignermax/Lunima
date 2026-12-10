using System.Diagnostics;
using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

/// <summary>
/// 2D/3D mode of the component FDTD dialog (#1719): the chosen mode reaches the solver,
/// the estimate is shown before the start and blocks a run that cannot fit, the run is
/// cancellable and leaves the UI thread free, and the result carries its tag.
/// </summary>
[Collection("LocalizationSingleton")]
public class ComponentSettingsDialogFdtdModeTests
{
    private const long Terabyte = 1L << 40;
    private const long Megabyte = 1L << 20;
    private const int UiThreadBudgetMs = 100;

    public ComponentSettingsDialogFdtdModeTests() =>
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);

    private static FdtdSMatrixRequest Request() => new()
    {
        Polygons = new[]
        {
            new FdtdPolygon { Points = new[] { new FdtdPoint(0, -0.25), new FdtdPoint(5, -0.25), new FdtdPoint(5, 0.25) } },
        },
        Ports = new[] { new FdtdPort { Name = "in", X = 0 }, new FdtdPort { Name = "out", X = 5 } },
        CaptureField = true,
    };

    private static FdtdSMatrixResult Result(bool is3D) => new()
    {
        Success = true,
        Is3D = is3D,
        Ports = new[] { "in", "out" },
        Wavelengths = new[] { 1.55 },
        Entries = new[] { new FdtdSEntry { Key = "out@0,in@0", Values = new[] { new Complex(0.9, 0) } } },
    };

    private static (ComponentSettingsDialogViewModel Vm, Mock<IFdtdSMatrixService> Service, Dictionary<string, ComponentSMatrixData> Store)
        Create(long availableBytes = Terabyte)
    {
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("ready"));
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync((FdtdSMatrixRequest r, IProgress<string>? _, CancellationToken _) => Result(r.Is3D));
        var store = new Dictionary<string, ComponentSMatrixData>();
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), fdtdService: service.Object,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(Request()))
        {
            AvailableMemoryBytes = () => availableBytes,
        };
        vm.Configure("comp", "comp", "Comp", store,
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        return (vm, service, store);
    }

    [Theory]
    [InlineData(false, "2D")]
    [InlineData(true, "3D")]
    public async Task Run_SendsTheChosenModeAndTagsTheResult(bool is3D, string tag)
    {
        var (vm, service, store) = Create();
        vm.Is3DMode = is3D;

        await vm.RecalculateSMatrixCommand.ExecuteAsync(null);

        service.Verify(s => s.SolveAsync(It.Is<FdtdSMatrixRequest>(r => r.Is3D == is3D && r.Timeout != null),
            It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        store["comp"].Dimensionality.ShouldBe(tag);
        vm.SMatrixEntries.ShouldAllBe(e => e.DimensionalityTag == tag);
    }

    [Fact]
    public void DefaultMode_Is2D_AndShowsAnEstimateBeforeTheStart()
    {
        var (vm, _, _) = Create();

        vm.Is3DMode.ShouldBeFalse();
        vm.ModeIndex.ShouldBe(0);
        vm.ShowModeSelector.ShouldBeTrue();
        vm.RunEstimateText.ShouldContain("2D");
        vm.RunEstimateText.ShouldContain("memory");
    }

    [Fact]
    public void Switching_To3D_UpdatesTheEstimate()
    {
        var (vm, _, _) = Create();
        var twoD = vm.RunEstimateText;

        vm.ModeIndex = 1;

        vm.Is3DMode.ShouldBeTrue();
        vm.RunEstimateText.ShouldContain("3D");
        vm.RunEstimateText.ShouldNotBe(twoD);
    }

    [Fact]
    public async Task ThreeD_RunsAt32PxPerUmAndSaysHowAccurateThatIs()
    {
        var (vm, service, _) = Create();

        vm.ModeIndex = 1;
        vm.RunEstimateText.ShouldContain("32 px/µm");
        vm.RunAccuracyText.ShouldContain("about 10 %");
        await vm.RecalculateSMatrixCommand.ExecuteAsync(null);

        service.Verify(s => s.SolveAsync(It.Is<FdtdSMatrixRequest>(r => r.Is3D && r.Resolution == 32),
            It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        vm.ModeIndex = 0;
        vm.RunEstimateText.ShouldContain("20 px/µm");
        vm.RunAccuracyText.ShouldContain("approximation");
    }

    [Fact]
    public async Task DockersMemoryLimit_ReplacesHostRamForTheVerdict()
    {
        var budget = new FdtdMemoryBudget(_ => Task.FromResult<long?>(64 * Megabyte), () => Terabyte);
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), fdtdService: Create().Service.Object,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(Request()), memoryBudget: budget);
        vm.Configure("comp", "comp", "Comp", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        vm.Is3DMode = true;

        await budget.ResolveAsync();
        for (int i = 0; i < 50 && !vm.IsRunEstimateBlocking; i++)
            await Task.Delay(10);

        vm.IsRunEstimateBlocking.ShouldBeTrue("64 MB of Docker memory cannot hold a 3D run");
    }

    [Fact]
    public async Task EstimateBeyondTheMachinesMemory_BlocksTheRun()
    {
        var (vm, service, store) = Create(availableBytes: 64 * Megabyte);
        vm.Is3DMode = true;

        vm.IsRunEstimateBlocking.ShouldBeTrue();
        vm.RunEstimateWarning.ShouldContain("Not started");
        vm.RecalculateSMatrixCommand.CanExecute(null).ShouldBeFalse();
        await vm.RecalculateSMatrixCommand.ExecuteAsync(null);

        service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(),
            It.IsAny<CancellationToken>()), Times.Never);
        store.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancelRun_StopsTheSolveAndKeepsTheStoredMatrix()
    {
        var (vm, service, store) = Create();
        var started = new TaskCompletionSource();
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns(async (FdtdSMatrixRequest _, IProgress<string>? _, CancellationToken ct) =>
               {
                   started.SetResult();
                   await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { });
                   return FdtdSMatrixResult.Fail("FDTD solve was cancelled.");
               });
        vm.Is3DMode = true;

        var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.CancelRunCommand.CanExecute(null).ShouldBeTrue();
        vm.CancelRunCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(10));

        vm.SolverStatus.ShouldContain("cancel", Case.Insensitive);
        vm.IsComputing.ShouldBeFalse();
        vm.HasRunProgress.ShouldBeFalse();
        store.ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_ReturnsControlToTheCallerWhileTheSolveRuns()
    {
        var (vm, service, _) = Create();
        var release = new TaskCompletionSource<FdtdSMatrixResult>();
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns(release.Task);
        vm.Is3DMode = true;

        var watch = Stopwatch.StartNew();
        var run = vm.RecalculateSMatrixCommand.ExecuteAsync(null);
        watch.Stop();

        watch.ElapsedMilliseconds.ShouldBeLessThan(UiThreadBudgetMs);
        run.IsCompleted.ShouldBeFalse();
        release.SetResult(Result(is3D: true));
        await run.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void LegacyNote_WithoutTag_IsStillShownWithItsDimensionality()
    {
        var (vm, _, store) = Create();
        store["comp"] = new ComponentSMatrixData
        {
            SourceNote = "FDTD Meep 2D",
            Wavelengths = { ["1550"] = new SMatrixWavelengthEntry { Rows = 1, Cols = 1, Real = { 1 }, Imag = { 0 } } },
        };

        vm.Configure("comp", "comp", "Comp", store,
            liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());

        vm.SMatrixEntries.Single().DimensionalityTag.ShouldBe("2D");
    }
}
