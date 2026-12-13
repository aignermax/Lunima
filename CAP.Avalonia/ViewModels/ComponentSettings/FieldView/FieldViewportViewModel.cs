using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

/// <summary>
/// Zoom state of the light-field view: the canvas reports its size and pointer gestures
/// (wheel zoom at the cursor, drag to pan, double-click to fit); the toolbar binds the zoom
/// buttons and percentage. Changing the zoom only changes how the existing image is drawn.
/// </summary>
public partial class FieldViewportViewModel : ObservableObject
{
    /// <summary>Zoom factor of one zoom-in click (one zoom-out click divides by it).</summary>
    public const double StepFactor = 1.25;

    private double _viewWidth;
    private double _viewHeight;

    /// <summary>Current zoom and pan.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomPercentText), nameof(IsZoomed))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand), nameof(FitCommand))]
    private FieldViewport _current = FieldViewport.Fit;

    /// <summary>Zoom relative to the fitted view, e.g. "250%" (formatted for the UI culture).</summary>
    public string ZoomPercentText => Current.Scale.ToString("P0", CultureInfo.CurrentCulture);

    /// <summary>True when the view is zoomed or panned away from the fitted drawing.</summary>
    public bool IsZoomed => !Current.IsFit;

    /// <summary>Records the size of the view the zoom applies to and keeps the drawing covering it.</summary>
    public void Resize(double width, double height)
    {
        _viewWidth = width;
        _viewHeight = height;
        Current = Current.ClampedTo(width, height);
    }

    /// <summary>Zooms by <paramref name="factor"/> keeping the view point (<paramref name="x"/>, <paramref name="y"/>) in place.</summary>
    public void ZoomAt(double x, double y, double factor) =>
        Current = Current.ZoomAt(x, y, factor, _viewWidth, _viewHeight);

    /// <summary>Pans the zoomed drawing by a pointer drag of (<paramref name="dx"/>, <paramref name="dy"/>) pixels.</summary>
    public void PanBy(double dx, double dy) => Current = Current.PanBy(dx, dy, _viewWidth, _viewHeight);

    /// <summary>Returns to the fitted view, e.g. when a new field or setup is shown.</summary>
    public void Reset() => Current = FieldViewport.Fit;

    /// <summary>Zooms in around the centre of the view.</summary>
    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => ZoomAt(_viewWidth / 2, _viewHeight / 2, StepFactor);

    /// <summary>Zooms out around the centre of the view.</summary>
    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => ZoomAt(_viewWidth / 2, _viewHeight / 2, 1 / StepFactor);

    /// <summary>Shows the whole field again.</summary>
    [RelayCommand(CanExecute = nameof(IsZoomed))]
    private void Fit() => Reset();

    private bool CanZoomIn => Current.Scale < FieldViewport.MaxScale;

    private bool CanZoomOut => Current.Scale > FieldViewport.MinScale;
}
