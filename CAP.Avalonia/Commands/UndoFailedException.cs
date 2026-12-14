namespace CAP.Avalonia.Commands;

/// <summary>Reports a retired undo step while preserving the original failure for diagnostics.</summary>
public sealed class UndoFailedException : InvalidOperationException
{
    /// <summary>Creates a failure identifying the step that could not be restored.</summary>
    public UndoFailedException(string description, Exception innerException)
        : base($"Could not undo '{description}'. This step was skipped; earlier undo steps are still available. " +
               "The design may be partially changed. Check it before continuing.", innerException)
        => Description = description;

    /// <summary>The retired command's description.</summary>
    public string Description { get; }
}
