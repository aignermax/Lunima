using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Draws a field image under the component outline. Both go through one
/// <see cref="FdtdFieldViewTransform"/> (µm, y up → pixels, y down), so the heat map and
/// the waveguide line up exactly. The image is blitted into one reusable bitmap: a frame
/// change is a 4-byte-per-pixel copy, cheap enough for the animation timer.
/// </summary>
public class FdtdFieldCanvas : Control
{
    /// <summary>Field whose extent and outline define the drawing.</summary>
    public static readonly StyledProperty<FdtdFieldData?> FieldProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FdtdFieldData?>(nameof(Field));

    /// <summary>Colourised map to draw (heat map or animation frame).</summary>
    public static readonly StyledProperty<FdtdFieldImage?> ImageProperty =
        AvaloniaProperty.Register<FdtdFieldCanvas, FdtdFieldImage?>(nameof(Image));

    private static readonly IPen OutlinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(200, 230, 230, 240)), 1.2);
    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(8, 8, 16));

    private WriteableBitmap? _bitmap;

    static FdtdFieldCanvas()
    {
        AffectsRender<FdtdFieldCanvas>(FieldProperty, ImageProperty);
    }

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

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (Field is not { } field)
            return;

        var transform = FdtdFieldViewTransform.Fit(field, Bounds.Width, Bounds.Height);
        var (left, top) = transform.ToView(field.MinX, field.MaxY);
        var (right, bottom) = transform.ToView(field.MaxX, field.MinY);
        var target = new Rect(left, top, right - left, bottom - top);

        if (Image is { } image && UpdateBitmap(image) is { } bitmap)
        {
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(bitmap, new Rect(0, 0, image.Width, image.Height), target);
        }

        foreach (var polygon in field.Outline)
            DrawOutline(context, transform, polygon);
    }

    private static void DrawOutline(DrawingContext context, FdtdFieldViewTransform transform, CAP_Core.Solvers.Fdtd.FdtdPolygon polygon)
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
