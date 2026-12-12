using System.Diagnostics;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>Slice navigation, 3D view and exports of the 3D field view.</summary>
[Collection("LocalizationSingleton")]
public class FdtdVolumeViewModelTests
{
    [Fact]
    public async Task A3DField_OpensOnTheCoreSliceOfTheElectricIntensity()
    {
        var field = new FdtdFieldViewModel();

        await field.ShowAsync(SyntheticFieldVolumeFactory.FieldWithVolume(), check: null);

        var vm = field.VolumeView;
        vm.HasVolume.ShouldBeTrue();
        vm.ComponentLabels.First().ShouldBe(FdtdFieldVolume.ElectricIntensity);
        vm.Axis.ShouldBe(FdtdVolumeAxis.Z);
        vm.SliceMaximum.ShouldBe(23);
        var z = vm.Volume!.Coordinate(FdtdVolumeAxis.Z, vm.SliceIndex);
        z.ShouldBeInRange(vm.Volume.CoreMinZ, vm.Volume.CoreMaxZ);
        vm.SliceImage.ShouldNotBeNull();
        vm.SliceFrame!.Outline.ShouldNotBeEmpty();
        vm.SliceText.ShouldContain("1550 nm");
        vm.ViewImage.ShouldNotBeNull();
    }

    [Fact]
    public async Task SetupPreviewAfterA3DRun_HidesThePrevious3DView()
    {
        var field = new FdtdFieldViewModel();
        await field.ShowAsync(SyntheticFieldVolumeFactory.FieldWithVolume(), check: null);

        field.ShowPreview(UnitTests.Solvers.Fdtd.Setup.FdtdSetupTests.Setup("meep3d"), Array.Empty<CAP_Core.Solvers.Fdtd.FdtdPolygon>(), "Meep");

        field.VolumeView.HasVolume.ShouldBeFalse();
        field.VolumeView.SliceImage.ShouldBeNull();
        field.HasSetup.ShouldBeTrue();
    }

    [Fact]
    public async Task A2DField_HidesThe3DView()
    {
        var field = new FdtdFieldViewModel();

        await field.ShowAsync(SyntheticFieldFactory.Bend(), check: null);

        field.VolumeView.HasVolume.ShouldBeFalse();
        field.VolumeView.SliceImage.ShouldBeNull();
    }

    [Fact]
    public async Task SwitchingTheAxis_ShowsACrossSectionOfStackHeight()
    {
        var vm = await Shown();

        vm.AxisIndex = (int)FdtdVolumeAxis.X;
        await vm.RefreshSliceAsync();

        vm.SliceMaximum.ShouldBe(39);
        vm.SliceIndex.ShouldBe(20);
        vm.CurrentSlice!.Height.ShouldBe(24);
        vm.SliceFrame!.MaxY.ShouldBe(SyntheticFieldVolumeFactory.CellHalfHeight, 1e-9);
    }

    [Fact]
    public async Task ScrollingAndScaleAndComponent_ChangeTheSlice()
    {
        var vm = await Shown();
        var core = vm.SliceImage;

        vm.SliceIndex = 23;
        await vm.RefreshSliceAsync();
        vm.SliceImage.ShouldNotBeSameAs(core);
        vm.CurrentSlice!.Values.Max().ShouldBeLessThan(0.01f);

        vm.IsLogScale = true;
        vm.SelectedComponentIndex = vm.ComponentLabels.IndexOf("Ey");
        vm.SliceIndex = 12;
        await vm.RefreshSliceAsync();
        vm.SelectedComponent.ShouldBe("Ey");
        vm.CurrentSlice!.Values.Min().ShouldBeLessThan(0f, "signed components keep their sign in dB");
    }

    [Fact]
    public async Task OrbitAndZoom_RenderANewViewWithTheNewCamera()
    {
        var vm = await Shown();
        var before = vm.ViewImage!;

        await vm.OrbitAsync(30, 10);
        await vm.ZoomAsync(2);

        vm.ViewImage!.Camera.YawDegrees.ShouldBe(before.Camera.YawDegrees + 30, 1e-9);
        vm.ViewImage.Camera.Zoom.ShouldBe(2);
        vm.ViewImage.Image.Bgra.ShouldNotBe(before.Image.Bgra);
    }

    [Fact]
    public async Task Orbit_ReturnsWithoutBlockingTheCaller()
    {
        var vm = await Shown();

        var watch = Stopwatch.StartNew();
        var render = vm.OrbitAsync(5, 0);
        watch.ElapsedMilliseconds.ShouldBeLessThan(100);
        await render;
    }

    [Fact]
    public async Task IsoSurfaceMode_RendersAndResetRestoresTheCamera()
    {
        var vm = await Shown();
        await vm.OrbitAsync(90, 0);

        vm.RenderModeIndex = (int)FdtdVolumeRenderMode.IsoSurface;
        vm.IsIsoSurface.ShouldBeTrue();
        await vm.ResetCameraCommand.ExecuteAsync(null);

        vm.ViewImage!.Camera.ShouldBe(FdtdVolumeCamera.Default);
    }

    [Fact]
    public async Task Exports_WriteThePngAndTheNpz()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lunima-volume-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var dialog = new Mock<IFileDialogService>();
            dialog.Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<string>(), "png", It.IsAny<string>()))
                  .ReturnsAsync(Path.Combine(dir, "slice.png"));
            dialog.Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<string>(), "npz", It.IsAny<string>()))
                  .ReturnsAsync(Path.Combine(dir, "field.npz"));
            var vm = await Shown();
            vm.FileDialogService = dialog.Object;

            await vm.ExportSlicePngCommand.ExecuteAsync(null);
            await vm.ExportRawDataCommand.ExecuteAsync(null);

            File.ReadAllBytes(Path.Combine(dir, "slice.png")).Take(4).ShouldBe(new byte[] { 137, 80, 78, 71 });
            new FileInfo(Path.Combine(dir, "field.npz")).Length.ShouldBeGreaterThan(0);
            vm.ExportStatus.ShouldContain("field.npz");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task CancellingTheSaveDialog_WritesNothing()
    {
        var dialog = new Mock<IFileDialogService>();
        dialog.Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
              .ReturnsAsync((string?)null);
        var vm = await Shown();
        vm.FileDialogService = dialog.Object;

        await vm.ExportRawDataCommand.ExecuteAsync(null);

        vm.ExportStatus.ShouldNotBeEmpty();
        vm.ExportStatus.ShouldNotContain(".npz");
    }

    [Fact]
    public void ExportImage_IsUpscaledWithTheOutlineDrawn()
    {
        var volume = SyntheticFieldVolumeFactory.Bend();
        var slice = FdtdVolumeSlicer.Slice(volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeAxis.Z, 12, false,
            SyntheticFieldFactory.Bend().Outline);
        var image = FdtdVolumeImages.Colourise(slice, signed: false);

        var export = FdtdVolumeImages.ForExport(image, slice);

        export.Width.ShouldBe(image.Width * (FdtdVolumeImages.ExportLongSide / image.Width));
        Enumerable.Range(0, export.Width * export.Height)
            .Count(p => export.Bgra[p * 4] == 240 && export.Bgra[p * 4 + 2] == 230).ShouldBeGreaterThan(100);
    }

    private static async Task<FdtdVolumeViewModel> Shown()
    {
        var vm = new FdtdVolumeViewModel();
        var field = SyntheticFieldVolumeFactory.FieldWithVolume();
        await vm.ShowAsync(field.Volume, field.Outline);
        return vm;
    }
}
