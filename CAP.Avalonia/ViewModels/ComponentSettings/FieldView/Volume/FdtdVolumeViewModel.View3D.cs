using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;

/// <summary>
/// Rotatable 3D view of the volume: maximum-intensity projection or iso-surface, rendered
/// in software on a worker thread at <see cref="RenderWidth"/>×<see cref="RenderHeight"/>.
/// Requests made while a render runs collapse into one follow-up render of the latest camera.
/// </summary>
public partial class FdtdVolumeViewModel
{
    /// <summary>Pixel size of the rendered 3D image (the view scales it to fit).</summary>
    public const int RenderWidth = 360, RenderHeight = 240;

    /// <summary>Iso level used until the user moves the slider.</summary>
    public const double DefaultIsoLevel = 0.3;

    private FdtdVolumeCamera _camera = FdtdVolumeCamera.Default;
    private Task _renderLoop = Task.CompletedTask;
    private bool _renderPending;

    /// <summary>0 = volume (maximum-intensity projection), 1 = iso-surface.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIsoSurface))]
    private int _renderModeIndex;

    /// <summary>Iso level on the display scale (0…1) for the iso-surface mode.</summary>
    [ObservableProperty]
    private double _isoLevel = DefaultIsoLevel;

    /// <summary>Last rendered 3D image with the camera it was rendered with.</summary>
    [ObservableProperty]
    private FdtdVolumeView3DImage? _viewImage;

    /// <summary>Current camera.</summary>
    public FdtdVolumeCamera Camera => _camera;

    /// <summary>True when the iso-surface mode is selected (shows the iso slider).</summary>
    public bool IsIsoSurface => RenderModeIndex == (int)FdtdVolumeRenderMode.IsoSurface;

    /// <summary>Waveguide outline of the shown field, for the 3D wireframe.</summary>
    public IReadOnlyList<FdtdPolygon> Outline => _outline;

    /// <summary>Rotates the camera (degrees) and re-renders.</summary>
    public Task OrbitAsync(double deltaYaw, double deltaPitch) => SetCameraAsync(_camera.Orbit(deltaYaw, deltaPitch));

    /// <summary>Zooms the camera by <paramref name="factor"/> and re-renders.</summary>
    public Task ZoomAsync(double factor) => SetCameraAsync(_camera.Zoomed(factor));

    /// <summary>Pans the camera by a screen offset in render pixels and re-renders.</summary>
    public Task PanAsync(double dx, double dy) => SetCameraAsync(_camera.Panned(dx, dy));

    /// <summary>Back to the default oblique view.</summary>
    [RelayCommand]
    private Task ResetCamera() => SetCameraAsync(FdtdVolumeCamera.Default);

    partial void OnRenderModeIndexChanged(int value) => _ = RenderViewAsync();

    partial void OnIsoLevelChanged(double value) => _ = RenderViewAsync();

    private Task SetCameraAsync(FdtdVolumeCamera camera)
    {
        _camera = camera;
        return RenderViewAsync();
    }

    /// <summary>
    /// Renders the current state off the UI thread. While a render runs, further calls only
    /// mark it stale; the running loop then renders once more with the latest state.
    /// </summary>
    public Task RenderViewAsync()
    {
        if (Volume == null)
            return Task.CompletedTask;
        _renderPending = true;
        if (_renderLoop.IsCompleted)
            _renderLoop = RenderLoopAsync();
        return _renderLoop;
    }

    private async Task RenderLoopAsync()
    {
        while (_renderPending && Volume is { } volume)
        {
            _renderPending = false;
            var (component, mode, iso, log, camera) =
                (SelectedComponent, (FdtdVolumeRenderMode)RenderModeIndex, (float)IsoLevel, IsLogScale, _camera);
            var image = await Task.Run(() =>
            {
                var rendering = FdtdVolumeRenderer.Render(volume, component, mode, iso, log, camera, RenderWidth, RenderHeight);
                return new FdtdVolumeView3DImage(FdtdVolumeImages.Colourise(rendering), volume, camera);
            }).ConfigureAwait(true);
            if (ReferenceEquals(volume, Volume))
                ViewImage = image;
        }
    }
}

/// <summary>A rendered 3D view with the volume and camera it shows, so overlays project identically.</summary>
/// <param name="Image">Colourised rendering.</param>
/// <param name="Volume">Volume rendered.</param>
/// <param name="Camera">Camera used.</param>
public sealed record FdtdVolumeView3DImage(FdtdFieldImage Image, FdtdFieldVolume Volume, FdtdVolumeCamera Camera);
