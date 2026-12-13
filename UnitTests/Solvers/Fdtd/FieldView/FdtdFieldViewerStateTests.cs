using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using UnitTests.Solvers.Fdtd.FieldView.Volume;
using UnitTests.Solvers.Fdtd.Setup;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>
/// Viewer state of the light field: zoom commands and their reset on a new field, the heat-map /
/// animation switch, the light-field / 3D tab and the notes strip under the viewer.
/// </summary>
[Collection("LocalizationSingleton")]
public class FdtdFieldViewerStateTests
{
    [Fact]
    public void ZoomCommands_FollowTheScaleLimits()
    {
        var viewport = new FieldViewportViewModel();
        viewport.Resize(400, 300);

        viewport.ZoomOutCommand.CanExecute(null).ShouldBeFalse("the fitted view is the widest");
        viewport.FitCommand.CanExecute(null).ShouldBeFalse();
        viewport.ZoomPercentText.ShouldContain("100");

        viewport.ZoomInCommand.Execute(null);

        viewport.Current.Scale.ShouldBe(FieldViewportViewModel.StepFactor);
        viewport.IsZoomed.ShouldBeTrue();
        viewport.ZoomPercentText.ShouldContain("125");
        viewport.ZoomOutCommand.CanExecute(null).ShouldBeTrue();
        viewport.FitCommand.CanExecute(null).ShouldBeTrue();

        viewport.FitCommand.Execute(null);
        viewport.Current.IsFit.ShouldBeTrue();
    }

    [Fact]
    public void ZoomIn_KeepsTheViewCentreFixed()
    {
        var viewport = new FieldViewportViewModel();
        viewport.Resize(400, 300);

        viewport.ZoomInCommand.Execute(null);

        viewport.Current.FromView(200, 150).X.ShouldBe(200, 1e-9);
        viewport.Current.FromView(200, 150).Y.ShouldBe(150, 1e-9);
    }

    [Fact]
    public void ZoomIn_StopsAtTheMaximum()
    {
        var viewport = new FieldViewportViewModel();
        viewport.Resize(400, 300);

        while (viewport.ZoomInCommand.CanExecute(null))
            viewport.ZoomInCommand.Execute(null);

        viewport.Current.Scale.ShouldBe(FieldViewport.MaxScale);
    }

    [Fact]
    public async Task NewField_ResetsTheZoom()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(), check: null);
        vm.Viewport.Resize(400, 300);
        vm.Viewport.ZoomAt(100, 100, 4);

        await vm.ShowAsync(SyntheticFieldFactory.Bend(wavelengths: 1), check: null);

        vm.Viewport.Current.IsFit.ShouldBeTrue();
    }

    [Fact]
    public async Task SetupPreviewAndOverlayToggle_ResetTheZoom()
    {
        var vm = new FdtdFieldViewModel();
        vm.Viewport.Resize(400, 300);
        vm.Viewport.ZoomAt(100, 100, 4);

        vm.ShowPreview(FdtdSetupTests.Setup(), SyntheticFieldFactory.Bend().Outline, "Meep 2D");
        vm.Viewport.Current.IsFit.ShouldBeTrue();
        vm.IsSetupOnly.ShouldBeTrue();
        vm.CellSizeShortText.ShouldContain("µm");

        await vm.ShowAsync(SyntheticFieldFactory.Bend() with { Setup = FdtdSetupTests.Setup() }, check: null);
        vm.Viewport.ZoomAt(100, 100, 4);
        vm.ShowSetup = false;
        vm.Viewport.Current.IsFit.ShouldBeTrue("the fitted area changes with the setup overlay");
    }

    [Fact]
    public async Task DisplayModeIndex_SwitchesBetweenHeatMapAndAnimation()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(), check: null);
        vm.DisplayModeIndex.ShouldBe(0);

        vm.DisplayModeIndex = 1;
        vm.ShowAnimation.ShouldBeTrue();
        vm.IsPlaying.ShouldBeFalse("choosing the animation shows it paused");
        vm.HasNotes.ShouldBeTrue("the time-sampling note explains what the playback shows");

        vm.TogglePlayCommand.Execute(null);
        vm.DisplayModeIndex = 0;
        vm.ShowAnimation.ShouldBeFalse();
        vm.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task DisplayModeIndex_WithoutTimeData_StaysOnTheHeatMap()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(frames: 0), check: null);

        vm.DisplayModeIndex = 1;

        vm.ShowAnimation.ShouldBeFalse();
        vm.HasNoTimeDataNote.ShouldBeTrue();
        vm.HasNotes.ShouldBeTrue();
    }

    [Fact]
    public async Task VolumeTab_IsOfferedOnlyWhileAVolumeIsShown()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldVolumeFactory.FieldWithVolume(), check: null);
        vm.IsFieldTabShown.ShouldBeTrue();

        vm.ResultTabIndex = 1;
        vm.IsVolumeTabShown.ShouldBeTrue();
        vm.IsFieldTabShown.ShouldBeFalse();

        await vm.ShowAsync(SyntheticFieldFactory.Bend(), check: null);

        vm.ResultTabIndex.ShouldBe(0, "a 2D result has no 3D tab to stay on");
        vm.IsVolumeTabShown.ShouldBeFalse();
        vm.IsFieldTabShown.ShouldBeTrue();
    }

    [Fact]
    public void EmptyView_HasNoNotesAndADashForTheCell()
    {
        var vm = new FdtdFieldViewModel();

        vm.HasContent.ShouldBeFalse();
        vm.HasNotes.ShouldBeFalse();
        vm.IsFieldTabShown.ShouldBeFalse();
        vm.CellSizeShortText.ShouldBe("—");
    }
}
