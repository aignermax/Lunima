using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Rotatable 3D view of a field volume. Shows the software rendering of the view model
/// scaled to fit, the waveguide outline as a wireframe (bottom and top of the core) and the
/// volume's bounding box, both projected with the camera the image was rendered with.
/// Left drag orbits, right drag pans, the wheel zooms; double-click resets the camera.
/// </summary>
public class FdtdVolumeView : Control
{
    /// <summary>Rendered image with its camera.</summary>
    public static readonly StyledProperty<FdtdVolumeView3DImage?> ViewImageProperty =
        AvaloniaProperty.Register<FdtdVolumeView, FdtdVolumeView3DImage?>(nameof(ViewImage));

    private const double DegreesPerPixel = 0.5;
    private const double WheelZoomStep = 1.15;

    private static readonly IPen OutlinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(230, 120, 200, 255)), 1.2);
    private static readonly IPen BoxPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(90, 160, 170, 200)), 1);
    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(8, 8, 16));

    private WriteableBitmap? _bitmap;
    private Point? _dragStart;
    private bool _panning;

    static FdtdVolumeView()
    {
        AffectsRender<FdtdVolumeView>(ViewImageProperty);
    }

    /// <summary>Initializes the view.</summary>
    public FdtdVolumeView()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    /// <summary>Rendered image with its camera.</summary>
    public FdtdVolumeView3DImage? ViewImage
    {
        get => GetValue(ViewImageProperty);
        set => SetValue(ViewImageProperty, value);
    }

    private FdtdVolumeViewModel? ViewModel => DataContext as FdtdVolumeViewModel;

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (ViewImage is not { } view || UpdateBitmap(view.Image) is not { } bitmap)
            return;
        var image = view.Image;
        var scale = Math.Min(Bounds.Width / image.Width, Bounds.Height / image.Height);
        var origin = new Point((Bounds.Width - image.Width * scale) / 2, (Bounds.Height - image.Height * scale) / 2);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            context.DrawImage(bitmap, new Rect(0, 0, image.Width, image.Height),
                new Rect(origin, new Size(image.Width * scale, image.Height * scale)));

        var projector = new FdtdVolumeProjector(view.Volume, view.Camera, image.Width, image.Height);
        Point Map(double x, double y, double z)
        {
            var (px, py, _) = projector.Project(x, y, z);
            return new Point(origin.X + px * scale, origin.Y + py * scale);
        }
        foreach (var (a, b) in FdtdVolumeWireframe.Box(view.Volume))
            context.DrawLine(BoxPen, Map(a.X, a.Y, a.Z), Map(b.X, b.Y, b.Z));
        foreach (var (a, b) in FdtdVolumeWireframe.Outline(view.Volume, ViewModel?.Outline ?? Array.Empty<CAP_Core.Solvers.Fdtd.FdtdPolygon>()))
            context.DrawLine(OutlinePen, Map(a.X, a.Y, a.Z), Map(b.X, b.Y, b.Z));
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount == 2)
        {
            ViewModel?.ResetCameraCommand.Execute(null);
            return;
        }
        var point = e.GetCurrentPoint(this);
        _panning = point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed;
        _dragStart = point.Position;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragStart is not { } start || ViewModel is not { } vm)
            return;
        var position = e.GetPosition(this);
        var delta = position - start;
        _dragStart = position;
        _ = _panning ? vm.PanAsync(delta.X * RenderScale(), delta.Y * RenderScale())
            : vm.OrbitAsync(-delta.X * DegreesPerPixel, delta.Y * DegreesPerPixel);
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragStart = null;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Capture can end without a release (window deactivated, popup opened, another control
    /// capturing); without resetting here the next plain mouse move would keep rotating.
    /// </remarks>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragStart = null;
        _panning = false;
    }

    /// <summary>True while a drag (rotate or pan) is in progress.</summary>
    internal bool IsDragging => _dragStart.HasValue;

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _ = ViewModel?.ZoomAsync(e.Delta.Y > 0 ? WheelZoomStep : 1 / WheelZoomStep);
        e.Handled = true;
    }

    /// <summary>Render pixels per view pixel, so a pan follows the pointer.</summary>
    private double RenderScale() =>
        Bounds.Width <= 0 || Bounds.Height <= 0 ? 1
            : 1 / Math.Min(Bounds.Width / FdtdVolumeViewModel.RenderWidth, Bounds.Height / FdtdVolumeViewModel.RenderHeight);

    private WriteableBitmap? UpdateBitmap(FdtdFieldImage image)
    {
        if (image.Width <= 0 || image.Height <= 0)
            return null;
        if (_bitmap == null || _bitmap.PixelSize.Width != image.Width || _bitmap.PixelSize.Height != image.Height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var buffer = _bitmap.Lock();
        for (int row = 0; row < image.Height; row++)
            Marshal.Copy(image.Bgra, row * image.Width * 4, buffer.Address + row * buffer.RowBytes, image.Width * 4);
        return _bitmap;
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
}
