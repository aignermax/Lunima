using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using CAP.Avalonia.Controls.Canvas.AnalysisOutput;
using CAP.Avalonia.Controls.Canvas.BendHandles;
using CAP.Avalonia.Controls.Canvas.CrossingDrag;
using CAP.Avalonia.Controls.Canvas.CutTool;
using CAP.Avalonia.Controls.Canvas.GateView;
using CAP.Avalonia.Controls.Canvas.LibraryDrop;
using CAP.Avalonia.Controls.Canvas.SegmentShiftHandles;
using CAP.Avalonia.Controls.Handlers;
using CAP.Avalonia.Controls.Rendering;
using CAP.Avalonia.Controls.Rendering.WorkspaceEmphasis;
using CAP.Avalonia.Gestures;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Controls;

public partial class DesignCanvas
{
    private GateConnectionGestureRecognizer? _gateConnectionGesture;

    private void InitGateConnectionGesture() =>
        _gateConnectionGesture = new GateConnectionGestureRecognizer(
            () => MainViewModel is { } main && ViewModel is { } canvas
                ? _gateViewRenderer.SceneFor(main.GateView.Graph, canvas)
                : ViewModels.Logic.GateView.Layout.GateViewScene.Empty, () => Zoom, InvalidateVisual);

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        OnTouchCaptureLost(e);
        if (_activeGesture != _gateConnectionGesture) return;
        _gateConnectionGesture?.Cancel();
        _activeGesture = null;
    }

    private void RenderGateView(DrawingContext context, CanvasRenderContext rc, DesignCanvasViewModel vm, ViewModels.Logic.GateView.GateViewViewModel gateView)
    {
        using (context.PushTransform(Matrix.CreateTranslation(vm.PanX, vm.PanY)))
        using (context.PushTransform(Matrix.CreateScale(Zoom, Zoom)))
        {
            _gridRenderer.RenderWorld(context, rc);
            _gateViewRenderer.Render(context, rc, gateView);
            rc.Labels.Flush(context, Zoom);
            _previewRenderer.Render(context, rc);
            _gateConnectionGesture?.Render(context, MainViewModel);
        }

        _overlayRenderer.Render(context, rc);
        GateViewLegendRenderer.Render(context, Bounds, gateView);
        Motion.EndFrame();
    }
}
