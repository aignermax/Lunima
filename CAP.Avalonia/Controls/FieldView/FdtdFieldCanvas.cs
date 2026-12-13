using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.Setup;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Draws a field image under the component outline. Both go through one
/// <see cref="FdtdFieldViewTransform"/> (µm, y up → pixels, y down), so the heat map and
/// the waveguide line up exactly. The image is blitted into one reusable bitmap only when a
/// different image arrives; zooming and panning through <see cref="Viewport"/> only change
/// the mapping the bitmap and overlays are drawn with.
/// </summary>
public class FdtdFieldCanvas : Control
{
    /// <summary>Field whose extent and outline define the drawing.</summary>
    public static readonly StyledProperty<FdtdFieldData?> FieldProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FdtdFieldData?>(nameof(Field));

    /// <summary>Colourised map to draw (heat map or animation frame).</summary>
    public static readonly StyledProperty<FdtdFieldImage?> ImageProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FdtdFieldImage?>(nameof(Image));

    /// <summary>Solver setup shown over the field or alone before a run.</summary>
    public static readonly StyledProperty<FdtdSetup?> SetupProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FdtdSetup?>(nameof(Setup));
    /// <summary>Whether to display setup annotations.</summary>
    public static readonly StyledProperty<bool> ShowSetupProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, bool>(nameof(ShowSetup), true);
    /// <summary>Component outline for a preview without field samples.</summary>
    public static readonly StyledProperty<IReadOnlyList<FdtdPolygon>?> PreviewOutlineProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, IReadOnlyList<FdtdPolygon>?>(nameof(PreviewOutline));
    /// <summary>Zoom and pan; null keeps the fitted view and ignores zoom gestures.</summary>
    public static readonly StyledProperty<FieldViewportViewModel?> ViewportProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FieldViewportViewModel?>(nameof(Viewport));
    /// <summary>Space kept free around the fitted drawing, e.g. under overlays floating on the canvas.</summary>
    public static readonly StyledProperty<Thickness> FitMarginProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, Thickness>(nameof(FitMargin));
    /// <summary>Solver setup.</summary>
    public FdtdSetup? Setup { get => GetValue(SetupProperty); set => SetValue(SetupProperty, value); }
    /// <summary>Setup visibility.</summary>
    public bool ShowSetup { get => GetValue(ShowSetupProperty); set => SetValue(ShowSetupProperty, value); }
    /// <summary>Preview geometry.</summary>
    public IReadOnlyList<FdtdPolygon>? PreviewOutline { get => GetValue(PreviewOutlineProperty); set => SetValue(PreviewOutlineProperty, value); }
    /// <summary>Zoom and pan of the drawing.</summary>
    public FieldViewportViewModel? Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }
    /// <summary>Space kept free around the fitted drawing.</summary>
    public Thickness FitMargin { get => GetValue(FitMarginProperty); set => SetValue(FitMarginProperty, value); }

    /// <summary>Zoom factor per mouse-wheel notch.</summary>
    public const double WheelZoomFactor = 1.2;

    private static readonly IPen OutlinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(200, 230, 230, 240)), 1.2);
    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(8, 8, 16));

    private WriteableBitmap? _bitmap;
    private FdtdFieldImage? _uploadedImage;
    private Point? _panOrigin;

    static FdtdFieldCanvas()
    {
        AffectsRender<FdtdFieldCanvas>(FieldProperty, ImageProperty, SetupProperty, ShowSetupProperty, PreviewOutlineProperty,
            FitMarginProperty);
    }

    /// <summary>Creates the canvas; it clips the zoomed drawing to its bounds.</summary>
    public FdtdFieldCanvas() => ClipToBounds = true;

    /// <summary>Field whose extent and outline define the drawing.</summary>
    public FdtdFieldData? Field
    {
        get => GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    /// <summary>Colourised map to draw.</summary>
    public FdtdFieldImage? Image
    {
        get => GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    /// <summary>
    /// The µm → view mapping used for the current size, zoom and pan, or null when there is
    /// nothing to draw.
    /// </summary>
    public FdtdFieldViewTransform? ViewTransform()
    {
        var field = Field;
        var setup = Setup ?? field?.Setup;
        if (field == null && setup == null) return null;
        var margin = FitMargin;
        var width = Math.Max(0, Bounds.Width - margin.Left - margin.Right);
        var height = Math.Max(0, Bounds.Height - margin.Top - margin.Bottom);
        var fitted = (setup != null && (ShowSetup || field == null)
            ? FdtdFieldViewTransform.Fit(setup.CellMin[0], setup.CellMin[1], setup.CellMax[0], setup.CellMax[1], width, height)
            : FdtdFieldViewTransform.Fit(field!, width, height)).Zoomed(1, margin.Left, margin.Top);
        var zoom = Viewport?.Current ?? FieldViewport.Fit;
        return fitted.Zoomed(zoom.Scale, zoom.OffsetX, zoom.OffsetY);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (ViewTransform() is not { } transform) return;
        var field = Field;
        var setup = Setup ?? field?.Setup;
        if (field != null && Image is { } image && UpdateBitmap(image) is { } bitmap)
        {
            var (left, top) = transform.ToView(field.MinX, field.MaxY);
            var (right, bottom) = transform.ToView(field.MaxX, field.MinY);
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(bitmap, new Rect(0, 0, image.Width, image.Height), new Rect(left, top, right - left, bottom - top));
        }
        foreach (var polygon in field?.Outline ?? PreviewOutline ?? Array.Empty<FdtdPolygon>())
            DrawOutline(context, transform, polygon);
        if (ShowSetup && setup != null) FdtdSetupDrawing.Draw(context, transform, setup);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewportProperty)
        {
            if (change.OldValue is FieldViewportViewModel old) old.PropertyChanged -= OnViewportChanged;
            if (change.NewValue is FieldViewportViewModel added)
            {
                added.PropertyChanged += OnViewportChanged;
                added.Resize(Bounds.Width, Bounds.Height);
            }
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Viewport?.Resize(e.NewSize.Width, e.NewSize.Height);
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Viewport == null || e.Delta.Y == 0) return;
        var at = e.GetPosition(this);
        Viewport.ZoomAt(at.X, at.Y, Math.Pow(WheelZoomFactor, e.Delta.Y));
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Viewport == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            Viewport.Reset();
            e.Handled = true;
            return;
        }
        _panOrigin = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_panOrigin is not { } origin || Viewport == null) return;
        var at = e.GetPosition(this);
        Viewport.PanBy(at.X - origin.X, at.Y - origin.Y);
        _panOrigin = at;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panOrigin == null) return;
        _panOrigin = null;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _panOrigin = null;
        base.OnPointerCaptureLost(e);
    }

    private void OnViewportChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FieldViewportViewModel.Current)) InvalidateVisual();
    }

    private static void DrawOutline(DrawingContext context, FdtdFieldViewTransform transform, FdtdPolygon polygon)
    {
        if (polygon.Points.Count < 2)
            return;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var (x0, y0) = transform.ToView(polygon.Points[0].X, polygon.Points[0].Y);
            ctx.BeginFigure(new Point(x0, y0), isFilled: false);
            foreach (var pt in polygon.Points.Skip(1))
            {
                var (x, y) = transform.ToView(pt.X, pt.Y);
                ctx.LineTo(new Point(x, y));
            }
            ctx.EndFigure(isClosed: true);
        }
        context.DrawGeometry(null, OutlinePen, geometry);
    }

    private WriteableBitmap? UpdateBitmap(FdtdFieldImage image)
    {
        if (image.Width <= 0 || image.Height <= 0)
            return null;
        if (ReferenceEquals(image, _uploadedImage) && _bitmap != null)
            return _bitmap;
        if (_bitmap == null || _bitmap.PixelSize.Width != image.Width || _bitmap.PixelSize.Height != image.Height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using (var buffer = _bitmap.Lock())
        {
            for (int row = 0; row < image.Height; row++)
                Marshal.Copy(image.Bgra, row * image.Width * 4, buffer.Address + row * buffer.RowBytes, image.Width * 4);
        }
        _uploadedImage = image;
        return _bitmap;
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _uploadedImage = null;
        base.OnDetachedFromVisualTree(e);
    }
}
