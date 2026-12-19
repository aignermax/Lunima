using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CAP_Core.Feedback;
using CAP.Avalonia.Services.AgentBridge.Tools.Session;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// The single screenshot path for feedback (the panel and the agent bridge's <c>report_issue</c>):
/// the editor shell as it looks now, with the feedback panel itself hidden for the capture. Without
/// a shell (the windowless agent host) it falls back to the canvas renderer the <c>screenshot</c>
/// tool uses. Runs on the UI thread and only when the user ticked the screenshot.
/// </summary>
public sealed class FeedbackScreenshotCapture
{
    /// <summary>File name of the screenshot attachment.</summary>
    public const string FileName = "screenshot.png";

    private const double LogicalDpi = 96;
    private const int CanvasFallbackWidthPixels = 1600;
    private readonly CanvasSnapshotRenderer? _canvasRenderer;
    private readonly Func<MainViewModel?> _main;
    private WeakReference<Control>? _shell;
    private WeakReference<Control>? _hiddenDuringCapture;

    /// <summary>Creates the capture.</summary>
    /// <param name="canvasRenderer">Canvas renderer for hosts without a shell; null when unavailable.</param>
    /// <param name="main">The editor, for the canvas fallback.</param>
    public FeedbackScreenshotCapture(CanvasSnapshotRenderer? canvasRenderer, Func<MainViewModel?> main)
    {
        (_canvasRenderer, _main) = (canvasRenderer, main);
    }

    /// <summary>Captures <paramref name="shell"/> from now on, hiding <paramref name="panel"/> while doing so.</summary>
    public void Attach(Control shell, Control panel)
    {
        _shell = new WeakReference<Control>(shell);
        _hiddenDuringCapture = new WeakReference<Control>(panel);
    }

    /// <summary>Captures the screenshot; throws <see cref="InvalidOperationException"/> when nothing can be captured.</summary>
    public async Task<FeedbackAttachment> CaptureAsync(CancellationToken cancellationToken)
    {
        // Let the busy state render before the capture occupies the UI thread.
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        var png = CaptureShell() ?? CaptureCanvas()
            ?? throw new InvalidOperationException("Nothing to capture: no editor window and no design canvas.");
        return new FeedbackAttachment(FileName, "image/png", png);
    }

    private byte[]? CaptureShell()
    {
        Control? shell = null;
        if (_shell?.TryGetTarget(out shell) != true || shell == null || shell.Bounds.Width < 1 || shell.Bounds.Height < 1)
            return null;
        Control? panel = null;
        _hiddenDuringCapture?.TryGetTarget(out panel);
        var wasVisible = panel?.IsVisible ?? false;
        try
        {
            // SetCurrentValue keeps the panel's IsOpen binding; a local value would replace it.
            panel?.SetCurrentValue(Visual.IsVisibleProperty, false);
            shell.UpdateLayout();
            var scaling = TopLevel.GetTopLevel(shell)?.RenderScaling ?? 1;
            var pixels = PixelSize.FromSize(shell.Bounds.Size, scaling);
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(LogicalDpi, LogicalDpi) * scaling);
            bitmap.Render(shell);
            using var stream = new MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        }
        finally
        {
            panel?.SetCurrentValue(Visual.IsVisibleProperty, wasVisible);
        }
    }

    private byte[]? CaptureCanvas()
    {
        if (_canvasRenderer == null || _main() is not { } main)
            return null;
        var region = ScreenshotTool.DesignRegion(main.Canvas);
        return region.Width > 0 && region.Height > 0
            ? _canvasRenderer.Render(main.Canvas, region, CanvasFallbackWidthPixels).Png
            : null;
    }
}
