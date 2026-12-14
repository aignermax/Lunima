namespace CAP.Avalonia.Commands;

/// <summary>
/// Reports an undo or redo step that threw and was retired from the history, while preserving
/// the original failure for diagnostics. The rest of the history stays usable.
/// </summary>
public abstract class HistoryStepFailedException : InvalidOperationException
{
    private const string CheckDesign = " The design may be partially changed. Check it before continuing.";

    /// <summary>Creates a failure for one retired history step.</summary>
    /// <param name="summary">User-facing sentence(s) describing what was skipped.</param>
    /// <param name="description">The retired command's description.</param>
    /// <param name="redoHistoryCleared">Whether redo entries were discarded along with the step.</param>
    /// <param name="innerException">The exception the command threw.</param>
    protected HistoryStepFailedException(string summary, string description, bool redoHistoryCleared,
        Exception innerException)
        : base(summary + CheckDesign, innerException)
    {
        Description = description;
        RedoHistoryCleared = redoHistoryCleared;
    }

    /// <summary>The retired command's description.</summary>
    public string Description { get; }

    /// <summary>Whether redo entries were discarded because they depended on the failed step.</summary>
    public bool RedoHistoryCleared { get; }
}
