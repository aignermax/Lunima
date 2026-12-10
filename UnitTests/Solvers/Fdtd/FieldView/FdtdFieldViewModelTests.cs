using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Heat map / animation switching, play-pause, the wavelength picker and dialog wiring.</summary>
[Collection("LocalizationSingleton")]
public class FdtdFieldViewModelTests
{
    [Fact]
    public async Task Show_StartsOnTheCentreWavelengthHeatMap()
    {
        var vm = new FdtdFieldViewModel();

        await vm.ShowAsync(SyntheticFieldFactory.Bend(wavelengths: 3), check: null);

        vm.HasField.ShouldBeTrue();
        vm.WavelengthLabels.ShouldBe(new[] { "1500 nm", "1550 nm", "1600 nm" });
        vm.SelectedWavelengthIndex.ShouldBe(1);
        vm.ShowAnimation.ShouldBeFalse();
        vm.IsPlaying.ShouldBeFalse();
        vm.CurrentImage.ShouldNotBeNull();
        vm.CurrentImage!.Width.ShouldBe(64);
    }

    [Fact]
    public async Task PickingAWavelength_SwapsTheHeatMap()
    {
        var field = SyntheticFieldFactory.Bend(wavelengths: 3);
        field = field with { Intensity = new[] { Uniform(field, 0f), Uniform(field, 0.5f), Uniform(field, 1f) } };
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(field, null);
        var centre = vm.CurrentImage;

        vm.SelectedWavelengthIndex = 2;

        vm.CurrentImage.ShouldNotBeSameAs(centre);
        vm.CurrentImage!.Bgra.ShouldBe(FdtdFieldColorMap.Intensity(field.Intensity[2], field.Width, field.Height).Bgra);
    }

    [Fact]
    public async Task Play_SwitchesToTheAnimationAndTicksAdvanceAndWrap()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(frames: 3), null);

        vm.TogglePlayCommand.Execute(null);

        vm.IsPlaying.ShouldBeTrue();
        vm.ShowAnimation.ShouldBeTrue();
        vm.FrameText.ShouldContain("1/3");
        vm.Tick();
        vm.FrameIndex.ShouldBe(1);
        vm.Tick();
        vm.Tick();
        vm.FrameIndex.ShouldBe(0);
    }

    [Fact]
    public async Task Pause_FreezesTheFrame()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(frames: 4), null);
        vm.TogglePlayCommand.Execute(null);
        vm.Tick();

        vm.TogglePlayCommand.Execute(null);
        vm.Tick();

        vm.IsPlaying.ShouldBeFalse();
        vm.ShowAnimation.ShouldBeTrue();
        vm.FrameIndex.ShouldBe(1);
    }

    [Fact]
    public async Task PickingAWavelengthWhilePlaying_StopsAndShowsTheHeatMap()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(), null);
        vm.TogglePlayCommand.Execute(null);

        vm.SelectedWavelengthIndex = 0;

        vm.IsPlaying.ShouldBeFalse();
        vm.ShowAnimation.ShouldBeFalse();
        vm.FrameText.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public async Task Show_ColourisesOffTheUiThreadAndPublishesOnIt()
    {
        var vm = new FdtdFieldViewModel();
        var field = SyntheticFieldFactory.Bend(size: 400, frames: 24);

        var show = vm.ShowAsync(field, null);

        // The 24 frames of 400×400 px are colourised on the thread pool, so the UI thread
        // gets the task back before the work is done and stays free meanwhile.
        show.IsCompleted.ShouldBeFalse();
        await show;
        vm.HasField.ShouldBeTrue();
        Dispatcher.UIThread.CheckAccess().ShouldBeTrue();
    }

    [Fact]
    public async Task Check_ShowsAgreementAndTheNonFundamentalNote()
    {
        var vm = new FdtdFieldViewModel();
        var field = SyntheticFieldFactory.Bend();
        var check = FdtdFieldPowerCheck.Evaluate(field.PortPower!, 0.80);

        await vm.ShowAsync(field, check);

        vm.HasPowerCheck.ShouldBeTrue();
        vm.PowerCheckAgrees.ShouldBeTrue();
        vm.PowerCheckText.ShouldContain("o2");
        vm.HasNonFundamentalNote.ShouldBeTrue();
    }

    [Fact]
    public async Task ShowNull_ClearsTheView()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(), null);

        await vm.ShowAsync(null, null);

        vm.HasField.ShouldBeFalse();
        vm.CurrentImage.ShouldBeNull();
        vm.WavelengthLabels.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public async Task Dialog_RunWithField_StoresItAndShowsItAgainWhenReopened()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lunima-field-dialog-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FdtdFieldStore(dir);
            var first = CreateDialog(store, ResultWithField());

            await first.RecalculateSMatrixCommand.ExecuteAsync(null);

            first.FieldView.HasField.ShouldBeTrue();
            first.FieldView.PowerCheckAgrees.ShouldBeTrue();
            first.FieldView.SourceText.ShouldContain("kB");
            File.Exists(store.PathFor("comp")).ShouldBeTrue();

            var reopened = CreateDialog(store, ResultWithField());
            await WaitUntil(() => reopened.FieldView.HasField);
            reopened.FieldView.PowerCheckAgrees.ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static ComponentSettingsDialogViewModel CreateDialog(FdtdFieldStore store, FdtdSMatrixResult result)
    {
        var component = global::UnitTests.TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("ready"));
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(result);
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), fdtdService: service.Object,
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest()),
            fieldStore: store);
        vm.Configure("comp", "comp", "Bend", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        return vm;
    }

    /// <summary>A run of the test component ("in"/"out") whose field reports |S21|² = 0.8 at 1550 nm.</summary>
    private static FdtdSMatrixResult ResultWithField()
    {
        var field = SyntheticFieldFactory.Bend() with
        {
            PortPower = new FdtdFieldPortPower("in", "out", 1.55, 1, 0.99, 1, 0.8),
        };
        var s21 = new Complex(Math.Sqrt(0.8), 0);
        return new FdtdSMatrixResult
        {
            Success = true,
            Ports = new[] { "in", "out" },
            Wavelengths = new[] { 1.55 },
            Entries = new[]
            {
                new FdtdSEntry { Key = "out@0,in@0", Values = new[] { s21 } },
                new FdtdSEntry { Key = "in@0,out@0", Values = new[] { s21 } },
            },
            Field = field,
        };
    }

    private static float[] Uniform(FdtdFieldData field, float value) => Enumerable.Repeat(value, field.PixelCount).ToArray();

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        condition().ShouldBeTrue();
    }
}
