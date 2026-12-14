namespace CAP.Avalonia.Commands;

/// <summary>
/// Several commands recorded as one undo step: executed in order, undone in reverse order,
/// so one Ctrl+Z reverts an edit that is built from existing commands (e.g. a cut crossing
/// plus the wire re-docked through it).
/// </summary>
public sealed class CompositeCommand : IUndoableCommand, History.IHistoryMetadata
{
    private readonly IReadOnlyList<IUndoableCommand> _steps;

    /// <summary>Creates the composite.</summary>
    /// <param name="description">Undo-history label.</param>
    /// <param name="steps">The commands, in execution order.</param>
    public CompositeCommand(string description, IReadOnlyList<IUndoableCommand> steps)
    {
        Description = description;
        _steps = steps;
    }

    /// <inheritdoc/>
    public string Description { get; }

    /// <inheritdoc/>
    public bool IsHistoryMetadataComplete => _steps.All(step =>
        step is History.IHistoryMetadata { IsHistoryMetadataComplete: true });

    /// <inheritdoc/>
    public History.CommandEdit? HistoryEdit
        => CombineEdits(_steps.OfType<History.IHistoryMetadata>().Select(step => step.HistoryEdit));

    /// <inheritdoc/>
    public History.CommandEdit? UndoHistoryEdit
        => CombineEdits(_steps.OfType<History.IHistoryMetadata>().Select(step => step.UndoHistoryEdit));

    private static History.CommandEdit? CombineEdits(IEnumerable<History.CommandEdit?> observations)
    {
        var edits = observations.OfType<History.CommandEdit>().ToArray();
        if (edits.Length == 0) return null;
        var kinds = edits.Select(edit => edit.Kind).Distinct().ToArray();
        return new(kinds.Length == 1 ? kinds[0] : "composite",
            edits.SelectMany(edit => edit.ComponentIds).Distinct(),
            edits.SelectMany(edit => edit.ConnectionIds).Distinct());
    }

    /// <inheritdoc/>
    public void Execute()
    {
        foreach (var step in _steps)
            step.Execute();
    }

    /// <inheritdoc/>
    public void Undo()
    {
        for (var i = _steps.Count - 1; i >= 0; i--)
            _steps[i].Undo();
    }
}
