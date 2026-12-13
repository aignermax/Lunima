using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;

namespace CAP.Avalonia.Controls.Plotting;

/// <summary>
/// The cascade check's chart: every gate output's worst margin (dB) over its logic depth, with the
/// 0 dB pass/fail line, so the first failing depth is visible at a glance. A thin Avalonia host for
/// <see cref="MarginDepthChartRenderer"/>; hovering a dot names the output, clicking it runs
/// <see cref="SelectCommand"/> with the output label.
/// </summary>
public class MarginDepthChart : Control
{
    /// <summary>The chart data; null draws nothing.</summary>
    public static readonly StyledProperty<MarginDepthChartModel?> ModelProperty =
        AvaloniaProperty.Register<MarginDepthChart, MarginDepthChartModel?>(nameof(Model));

    /// <summary>Output label drawn with an accent ring, e.g. the selected table row.</summary>
    public static readonly StyledProperty<string?> HighlightedOutputProperty =
        AvaloniaProperty.Register<MarginDepthChart, string?>(nameof(HighlightedOutput));

    /// <summary>Receives the clicked output label.</summary>
    public static readonly StyledProperty<ICommand?> SelectCommandProperty =
        AvaloniaProperty.Register<MarginDepthChart, ICommand?>(nameof(SelectCommand));

    /// <summary>Title of the depth axis.</summary>
    public static readonly StyledProperty<string> DepthAxisTitleProperty =
        AvaloniaProperty.Register<MarginDepthChart, string>(nameof(DepthAxisTitle), "");

    /// <summary>Label of the first-failure marker.</summary>
    public static readonly StyledProperty<string> FirstFailureLabelProperty =
        AvaloniaProperty.Register<MarginDepthChart, string>(nameof(FirstFailureLabel), "");

    /// <summary>Tooltip format: {0} output, {1} depth, {2} signed margin in dB.</summary>
    public static readonly StyledProperty<string> PointToolTipFormatProperty =
        AvaloniaProperty.Register<MarginDepthChart, string>(nameof(PointToolTipFormat), "{0} · {1} · {2} dB");

    private const double HitTolerance = 8;
    private const double FallbackFontSize = 11;
    private MarginDepthPoint? _hovered;

    static MarginDepthChart()
    {
        AffectsRender<MarginDepthChart>(ModelProperty, HighlightedOutputProperty, DepthAxisTitleProperty, FirstFailureLabelProperty);
    }

    /// <summary>The chart data; null draws nothing.</summary>
    public MarginDepthChartModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    /// <summary>Output label drawn with an accent ring.</summary>
    public string? HighlightedOutput { get => GetValue(HighlightedOutputProperty); set => SetValue(HighlightedOutputProperty, value); }

    /// <summary>Receives the clicked output label.</summary>
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }

    /// <summary>Title of the depth axis.</summary>
    public string DepthAxisTitle { get => GetValue(DepthAxisTitleProperty); set => SetValue(DepthAxisTitleProperty, value); }

    /// <summary>Label of the first-failure marker.</summary>
    public string FirstFailureLabel { get => GetValue(FirstFailureLabelProperty); set => SetValue(FirstFailureLabelProperty, value); }

    /// <summary>Tooltip format: {0} output, {1} depth, {2} signed margin in dB.</summary>
    public string PointToolTipFormat { get => GetValue(PointToolTipFormatProperty); set => SetValue(PointToolTipFormatProperty, value); }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = Layout()?.HitTest(e.GetPosition(this), HitTolerance);
        if (point == _hovered) return;
        _hovered = point;
        Cursor = point == null ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, point == null ? null : string.Format(CultureInfo.CurrentCulture, PointToolTipFormat,
            point.Output, point.Depth, SignedDecibels(point.MarginDb)));
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovered = null;
        ToolTip.SetTip(this, null);
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Layout()?.HitTest(e.GetPosition(this), HitTolerance) is not { } point) return;
        if (SelectCommand?.CanExecute(point.Output) != true) return;
        SelectCommand.Execute(point.Output);
        e.Handled = true;
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Layout() is not { } layout) return;
        new MarginDepthChartRenderer(context, layout, Palette(), new(DepthAxisTitle, FirstFailureLabel))
            .Render(HighlightedOutput);
    }

    internal static string SignedDecibels(double marginDb) => double.IsPositiveInfinity(marginDb) ? "+∞"
        : double.IsNegativeInfinity(marginDb) ? "−∞"
        : marginDb.ToString("+0.00;−0.00;0.00", CultureInfo.CurrentCulture);

    private MarginDepthChartLayout? Layout() => Model is { } model ? new(model, Bounds.Size) : null;

    private MarginDepthChartPalette Palette() => new(
        Brush("Brush.Text.Primary"), Brush("Brush.Text.Tertiary"), Brush("Brush.Border.Subtle"),
        Brush("Brush.Border.Default"), Brush("Brush.Danger"), Brush("Brush.Danger.Subtle"), Brush("Brush.Success"),
        Brush("Brush.Surface.Raised"), Brush("Brush.Accent"),
        new Typeface(this.TryFindResource("Font.Ui", out var font) && font is FontFamily family ? family : FontFamily.Default),
        this.TryFindResource("FontSize.Caption", out var size) && size is double caption ? caption : FallbackFontSize);

    private IBrush Brush(string key) => this.TryFindResource(key, out var value) && value is IBrush brush ? brush : Brushes.Gray;
}
