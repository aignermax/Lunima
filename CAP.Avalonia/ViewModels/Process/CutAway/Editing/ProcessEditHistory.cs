using System;
using System.Collections.Generic;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Editing;

/// <summary>One finished edit: a whole drag or one typed value.</summary>
/// <param name="Ref">The value that changed.</param>
/// <param name="Before">Value before the edit; null when it was undeclared.</param>
/// <param name="After">Value after the edit; null when it was cleared.</param>
public sealed record ProcessEditEntry(ProcessValueRef Ref, double? Before, double? After);

/// <summary>
/// Undo and redo stacks of the process editor's value edits. A drag is recorded once when it ends,
/// so one Ctrl+Z takes back the whole drag rather than one pixel of it.
/// </summary>
public sealed class ProcessEditHistory
{
    private readonly Stack<ProcessEditEntry> _undo = new();
    private readonly Stack<ProcessEditEntry> _redo = new();

    /// <summary>True when there is an edit to take back.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>True when there is an undone edit to repeat.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Raised whenever <see cref="CanUndo"/> or <see cref="CanRedo"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Records a finished edit; an edit that changed nothing is ignored.</summary>
    public void Record(ProcessEditEntry entry)
    {
        if (Nullable.Equals(entry.Before, entry.After))
            return;
        _undo.Push(entry);
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves the latest edit to the redo stack and returns it, or null when there is none.</summary>
    public ProcessEditEntry? TakeUndo() => Move(_undo, _redo);

    /// <summary>Moves the latest undone edit back to the undo stack and returns it, or null when there is none.</summary>
    public ProcessEditEntry? TakeRedo() => Move(_redo, _undo);

    /// <summary>Forgets every edit, e.g. after another process was loaded.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private ProcessEditEntry? Move(Stack<ProcessEditEntry> from, Stack<ProcessEditEntry> to)
    {
        if (from.Count == 0)
            return null;
        var entry = from.Pop();
        to.Push(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return entry;
    }
}
