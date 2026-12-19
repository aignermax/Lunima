using CAP.Avalonia.ViewModels.Canvas;

namespace CAP.Avalonia.ViewModels.Panels.Interaction;

/// <summary>
/// The view-model half of Escape on the canvas (the canvas itself first cancels a pointer gesture
/// still in progress): a connection waiting for its second pin is dropped, the next Escape leaves
/// any tool for Select. Each step restores the tool's status prompt.
/// </summary>
internal sealed class CanvasEscapeSequence
{
    private readonly CanvasConnectionGesture _connectionGesture;
    private readonly DesignCanvasViewModel _canvas;
    private readonly Func<InteractionMode> _currentMode;
    private readonly Action _selectMode;
    private readonly Action _showModeStatus;

    public CanvasEscapeSequence(CanvasConnectionGesture connectionGesture, DesignCanvasViewModel canvas,
        Func<InteractionMode> currentMode, Action selectMode, Action showModeStatus)
    {
        _connectionGesture = connectionGesture;
        _canvas = canvas;
        _currentMode = currentMode;
        _selectMode = selectMode;
        _showModeStatus = showModeStatus;
    }

    /// <summary>Runs one Escape step.</summary>
    /// <returns>False when already in Select with nothing pending, so the caller may use the key.</returns>
    public bool Run()
    {
        if (_connectionGesture.HasPendingStart)
        {
            _connectionGesture.Reset();
            _canvas.ClearPinHighlight();
            _showModeStatus();
            return true;
        }
        if (_currentMode() == InteractionMode.Select)
            return false;
        _selectMode();
        return true;
    }
}
