namespace CAP.Avalonia.Commands;

/// <summary>Reports a retired redo step while preserving the original failure for diagnostics.</summary>
public sealed class RedoFailedException : HistoryStepFailedException
{
    /// <summary>Creates a failure identifying the step that could not be re-applied.</summary>
    /// <param name="description">The retired command's description.</param>
    /// <param name="redoHistoryCleared">Whether the later redo steps were discarded with the step.</param>
    /// <param name="innerException">The exception the command threw.</param>
    public RedoFailedException(string description, bool redoHistoryCleared, Exception innerException)
        : base($"Could not redo '{description}'. This step was skipped; the undo history is still available." +
               (redoHistoryCleared ? " The remaining redo steps were cleared." : ""),
            description, redoHistoryCleared, innerException)
    {
    }
}
