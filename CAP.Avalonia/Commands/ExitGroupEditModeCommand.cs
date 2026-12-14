using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Undoable command for exiting ComponentGroup edit mode.
/// Allows undo to re-enter edit mode and redo to exit again.
/// </summary>
public class ExitGroupEditModeCommand : IUndoableCommand, History.IHistoryMetadata
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly ComponentGroup _group;

    /// <summary>
    /// Creates a command to exit the current group edit mode.
    /// </summary>
    /// <param name="canvas">The canvas view model managing edit mode state.</param>
    /// <param name="group">The group being exited (captured for undo re-entry).</param>
    public ExitGroupEditModeCommand(DesignCanvasViewModel canvas, ComponentGroup group)
    {
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _group = group ?? throw new ArgumentNullException(nameof(group));
    }

    /// <inheritdoc />
    public string Description => $"Exit group edit mode: {_group.GroupName}";

    /// <inheritdoc />
    public History.CommandEdit? HistoryEdit => _historyGroupId is { } id
        ? new("leave_group", [id], []) : null;
    private Guid? _historyGroupId;

    /// <inheritdoc />
    public History.CommandEdit? UndoHistoryEdit { get; private set; }

    /// <inheritdoc />
    public void Execute()
    {
        var before = _canvas.CurrentEditGroup;
        _canvas.ExitGroupEditMode();
        _historyGroupId = before != _canvas.CurrentEditGroup ? before?.Id : null;
    }

    /// <inheritdoc />
    public void Undo()
    {
        UndoHistoryEdit = null;
        var before = _canvas.CurrentEditGroup;
        _canvas.EnterGroupEditMode(_group);
        if (_canvas.CurrentEditGroup == _group && before != _group)
            UndoHistoryEdit = new("leave_group", [_group.Id], []);
    }
}
