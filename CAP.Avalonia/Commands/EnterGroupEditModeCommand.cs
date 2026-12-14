using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Undoable command for entering ComponentGroup edit mode.
/// Allows undo to exit edit mode and redo to re-enter it.
/// </summary>
public class EnterGroupEditModeCommand : IUndoableCommand, History.IHistoryMetadata
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly ComponentGroup _group;

    /// <summary>
    /// Creates a command to enter edit mode for the specified group.
    /// </summary>
    /// <param name="canvas">The canvas view model managing edit mode state.</param>
    /// <param name="group">The group to enter edit mode for.</param>
    public EnterGroupEditModeCommand(DesignCanvasViewModel canvas, ComponentGroup group)
    {
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _group = group ?? throw new ArgumentNullException(nameof(group));
    }

    /// <inheritdoc />
    public string Description => $"Enter group edit mode: {_group.GroupName}";

    /// <inheritdoc />
    public History.CommandEdit? HistoryEdit => _historyChanged
        ? new("enter_group", [_group.Id], []) : null;
    private bool _historyChanged;

    /// <inheritdoc />
    public History.CommandEdit? UndoHistoryEdit { get; private set; }

    /// <inheritdoc />
    public void Execute()
    {
        var before = _canvas.CurrentEditGroup;
        _canvas.EnterGroupEditMode(_group);
        _historyChanged = _canvas.CurrentEditGroup == _group && before != _group;
    }

    /// <inheritdoc />
    public void Undo()
    {
        UndoHistoryEdit = null;
        var before = _canvas.CurrentEditGroup;
        _canvas.ExitGroupEditMode();
        if (before != null && before != _canvas.CurrentEditGroup)
            UndoHistoryEdit = new("enter_group", [before.Id], []);
    }
}
