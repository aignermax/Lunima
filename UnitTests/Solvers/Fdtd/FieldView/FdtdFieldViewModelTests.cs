using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Heat map / animation switching, play-pause and the wavelength picker.</summary>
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

    private static float[] Uniform(FdtdFieldData field, float value) => Enumerable.Repeat(value, field.PixelCount).ToArray();
}
