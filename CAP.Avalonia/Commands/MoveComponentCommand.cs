using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Command for moving a component on the canvas.
/// Supports merging multiple small moves into one command.
/// Uses the Core Component reference instead of ComponentViewModel to survive delete/undo cycles.
/// </summary>
public class MoveComponentCommand : IMergeableCommand, History.IHistoryMetadata
{
    private const double MovementTolerance = 0.001;
    private readonly DesignCanvasViewModel _canvas;
    private readonly Component _component;
    private readonly RouteGeometrySnapshot _routesBefore;
    private readonly double _startX;
    private readonly double _startY;
    private double _endX;
    private double _endY;

    /// <summary>
    /// Time window in milliseconds for merging move commands.
    /// </summary>
    private static readonly TimeSpan MergeTimeWindow = TimeSpan.FromMilliseconds(500);
    private DateTime _lastMoveTime;

    public MoveComponentCommand(
        DesignCanvasViewModel canvas,
        ComponentViewModel componentViewModel,
        double startX,
        double startY,
        double endX,
        double endY)
    {
        _canvas = canvas;
        _routesBefore = canvas.DragRouteSnapshot ?? RouteGeometrySnapshot.Capture(canvas);
        _component = componentViewModel.Component;
        _startX = startX;
        _startY = startY;
        _endX = endX;
        _endY = endY;
        _lastMoveTime = DateTime.Now;
    }

    public string Description => $"Move {_component.Identifier}";

    /// <inheritdoc/>
    public History.CommandEdit? HistoryEdit => _historyChanged
        ? new("move", [_component.Id], []) : null;
    private bool _historyChanged;

    /// <inheritdoc/>
    public History.CommandEdit? UndoHistoryEdit { get; private set; }

    public void Execute()
    {
        _historyChanged = false;
        // Don't move locked components
        if (_component.IsLocked)
            return;

        // Find the current ComponentViewModel for this component
        var componentViewModel = _canvas.ViewModelOf(_component);
        if (componentViewModel == null)
            return; // Component no longer exists in canvas

        try
        {
            _canvas.BeginCommandExecution();

            // Move to end position
            var deltaX = _endX - componentViewModel.X;
            var deltaY = _endY - componentViewModel.Y;

            if (Math.Abs(deltaX) > MovementTolerance || Math.Abs(deltaY) > MovementTolerance)
            {
                _canvas.MoveComponent(componentViewModel, deltaX, deltaY);
            }
        }
        finally
        {
            _historyChanged = HasDisplacement
                && Math.Abs(_component.PhysicalX - _endX) <= MovementTolerance
                && Math.Abs(_component.PhysicalY - _endY) <= MovementTolerance;
            _canvas.EndCommandExecution();
        }
    }

    public void Undo()
    {
        UndoHistoryEdit = null;
        // Restoring wires publishes further document changes after the position move.
        // Capture the derived carrier grid only once that entire restore is finished.
        using var bounds = _canvas.Dies.DeferScopeBoundsUpdates();
        _canvas.Routing.RestoreMove(UndoPosition, () => _routesBefore.Restore(_canvas));
    }

    private void UndoPosition()
    {
        // Find the current ComponentViewModel for this component
        var componentViewModel = _canvas.ViewModelOf(_component);
        if (componentViewModel == null)
            return; // Component no longer exists in canvas

        try
        {
            _canvas.BeginCommandExecution();

            // Move back to start position
            var deltaX = _startX - componentViewModel.X;
            var deltaY = _startY - componentViewModel.Y;
            var before = (_component.PhysicalX, _component.PhysicalY);
            _canvas.MoveComponent(componentViewModel, deltaX, deltaY);
            if (before != (_component.PhysicalX, _component.PhysicalY))
                UndoHistoryEdit = new("move", [_component.Id], []);
            _canvas.Router.PathfindingGrid?.UpdateComponentObstacle(_component);
        }
        finally
        {
            _canvas.EndCommandExecution();
        }
    }

    public bool CanMergeWith(IUndoableCommand other)
    {
        if (other is not MoveComponentCommand otherMove)
            return false;

        // Only merge if it's the same component and within the time window
        return otherMove._component == _component &&
               DateTime.Now - _lastMoveTime < MergeTimeWindow;
    }

    private bool HasDisplacement => Math.Abs(_startX - _endX) > MovementTolerance
        || Math.Abs(_startY - _endY) > MovementTolerance;

    public void MergeWith(IUndoableCommand other)
    {
        if (other is MoveComponentCommand otherMove)
        {
            // Keep start position, update end position
            _endX = otherMove._endX;
            _endY = otherMove._endY;
            _historyChanged = (_historyChanged || otherMove._historyChanged) && HasDisplacement;
            _lastMoveTime = DateTime.Now;
        }
    }
}
