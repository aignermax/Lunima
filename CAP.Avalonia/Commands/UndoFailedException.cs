namespace CAP.Avalonia.Commands;

/// <summary>Reports a retired undo step while preserving the original failure for diagnostics.</summary>
public sealed class UndoFailedException : HistoryStepFailedException
{
    /// <summary>Creates a failure identifying the step that could not be restored.</summary>
    /// <param name="description">The retired command's description.</param>
    /// <param name="redoHistoryCleared">Whether the redo history was discarded with the step.</param>
    /// <param name="innerException">The exception the command threw.</param>
    public UndoFailedException(string description, bool redoHistoryCleared, Exception innerException)
        : base($"Could not undo '{description}'. This step was skipped; earlier undo steps are still available." +
               (redoHistoryCleared ? " The redo history was cleared." : ""),
            description, redoHistoryCleared, innerException)
    {
    }
}
