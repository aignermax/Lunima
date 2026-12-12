using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView.Volume;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual walkthrough of the 3D field view (#1719) on the synthetic 3D bend volume: core-plane
/// slice with the volume view, a vertical cross-section of Ey in dB, the iso-surface from a
/// rotated camera, and the light field section of the dialog with both the 2D and the 3D view.
/// Opt-in (<c>UI_SHOT_DIR</c>).
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1719FieldVolumeScreenshotTests
{
    private const int PanelWidth = 680;
    private const int PanelHeight = 830;

    [AvaloniaFact]
    public async Task CaptureVolumeViewWalkthrough()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return;
        var dir = Path.Combine(Environment.GetEnvironmentVariable("UI_SHOT_DIR")!, "issue-1719-viewer");
        Directory.CreateDirectory(dir);

        var field = new FdtdFieldViewModel();
        await field.ShowAsync(SyntheticFieldVolumeFactory.FieldWithVolume(), check: null);
        var vm = field.VolumeView;
        vm.HasVolume.ShouldBeTrue();

        var window = Open(new FdtdVolumePanel { DataContext = vm }, PanelHeight);
        Snap(window, Path.Combine(dir, "01-core-slice-and-volume.png"));

        vm.AxisIndex = (int)FdtdVolumeAxis.Y;
        vm.SliceIndex = 20;
        vm.SelectedComponentIndex = vm.ComponentLabels.IndexOf("Ey");
        vm.IsLogScale = true;
        await vm.RefreshSliceAsync();
        await vm.RenderViewAsync();
        Snap(window, Path.Combine(dir, "02-cross-section-ey-db.png"));

        vm.IsLogScale = false;
        vm.SelectedComponentIndex = 0;
        vm.AxisIndex = (int)FdtdVolumeAxis.Z;
        vm.RenderModeIndex = (int)FdtdVolumeRenderMode.IsoSurface;
        await vm.OrbitAsync(-40, 15);
        await vm.ZoomAsync(1.3);
        await vm.RefreshSliceAsync();
        Snap(window, Path.Combine(dir, "03-iso-surface-rotated.png"));
        window.Close();

        var full = Open(new ScrollViewer { Content = new FdtdFieldPanel { DataContext = field } }, 1500);
        Snap(full, Path.Combine(dir, "04-field-section-2d-and-3d.png"));
        full.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static Window Open(Control content, int height)
    {
        var window = new Window
        {
            Width = PanelWidth, Height = height,
            Background = new SolidColorBrush(Color.FromRgb(20, 21, 26)),
            Content = new Border { Padding = new Avalonia.Thickness(16), Child = content },
        };
        window.Show();
        return window;
    }

    private static void Snap(Window window, string path)
    {
        for (int i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
        var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap!, path).Length.ShouldBeGreaterThan(0);
    }
}
