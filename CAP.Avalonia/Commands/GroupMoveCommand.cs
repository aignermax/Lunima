using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Command for moving multiple components as a single undoable operation.
/// All components move by the same delta.
/// Uses Core Component references instead of ComponentViewModels to survive delete/undo cycles.
/// </summary>
public class GroupMoveCommand : IUndoableCommand, History.IHistoryMetadata
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly RouteGeometrySnapshot _routesBefore;
    private readonly List<Component> _components;
    private readonly double _deltaX;
    private readonly double _deltaY;
    private bool _isFirstExecution = true;
    private readonly List<Guid> _movedIds = new();
    private readonly List<Guid> _undoMovedIds = new();

    /// <summary>
    /// Creates a group move command.
    /// </summary>
    /// <param name="canvas">The canvas ViewModel.</param>
    /// <param name="components">Components to move.</param>
    /// <param name="deltaX">Horizontal movement in micrometers.</param>
    /// <param name="deltaY">Vertical movement in micrometers.</param>
    public GroupMoveCommand(
        DesignCanvasViewModel canvas,
        IReadOnlyList<ComponentViewModel> components,
        double deltaX,
        double deltaY)
    {
        _canvas = canvas;
        _routesBefore = canvas.DragRouteSnapshot ?? RouteGeometrySnapshot.Capture(canvas);
        _components = components.Select(c => c.Component).ToList();
        _deltaX = deltaX;
        _deltaY = deltaY;
    }

    /// <inheritdoc />
    public string Description => $"Move {_components.Count} components";

    /// <inheritdoc/>
    public History.CommandEdit? HistoryEdit => _movedIds.Count == 0 ? null : new("move", _movedIds, []);

    /// <inheritdoc/>
    public History.CommandEdit? UndoHistoryEdit => _undoMovedIds.Count == 0 ? null : new("move", _undoMovedIds, []);

    /// <inheritdoc />
    public void Execute()
    {
        _movedIds.Clear();
        // On first execution, components are already at their final position from the drag operation.
        // Only execute the move on Redo (when _isFirstExecution is false).
        if (_isFirstExecution)
        {
            if (_deltaX != 0 || _deltaY != 0)
                _movedIds.AddRange(_components.Where(c => !c.IsLocked && _canvas.ViewModelOf(c) != null).Select(c => c.Id));
            _isFirstExecution = false;
            return;
        }

        try
        {
            _canvas.BeginCommandExecution();
            MoveAll(_deltaX, _deltaY, _movedIds);
        }
        finally
        {
            _canvas.EndCommandExecution();
        }
    }

    /// <inheritdoc />
    public void Undo()
    {
        _undoMovedIds.Clear();
        _canvas.Routing.RestoreMove(UndoPositions, () => _routesBefore.Restore(_canvas));
    }

    private void UndoPositions()
    {
        try
        {
            _canvas.BeginCommandExecution();
            MoveAll(-_deltaX, -_deltaY, _undoMovedIds);
            foreach (var component in _components)
                _canvas.Router.PathfindingGrid?.UpdateComponentObstacle(component);
        }
        finally
        {
            _canvas.EndCommandExecution();
        }
    }

    private void MoveAll(double dx, double dy, List<Guid> movedIds)
    {
        foreach (var comp in _components)
        {
            // Skip locked components
            if (comp.IsLocked)
                continue;

            // Find the current ComponentViewModel for this component
            var componentViewModel = _canvas.ViewModelOf(comp);
            if (componentViewModel != null)
            {
                var before = (comp.PhysicalX, comp.PhysicalY);
                _canvas.MoveComponent(componentViewModel, dx, dy);
                if (before != (comp.PhysicalX, comp.PhysicalY))
                    movedIds.Add(comp.Id);
            }
        }
    }
}
