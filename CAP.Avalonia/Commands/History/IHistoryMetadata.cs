namespace CAP.Avalonia.Commands.History;

/// <summary>Optional factual metadata for a command's direct edits, excluding derived routing work.</summary>
public interface IHistoryMetadata
{
    /// <summary>The direct edit, or null when execution made no change.</summary>
    CommandEdit? HistoryEdit { get; }

    /// <summary>The direct undo edit, or null when undo made no change.</summary>
    CommandEdit? UndoHistoryEdit => HistoryEdit;

    /// <summary>False when a composite includes steps without factual metadata.</summary>
    bool IsHistoryMetadataComplete => true;
}

/// <summary>Identifiers known by the command; these are never inferred from its description.</summary>
public sealed record CommandEdit(string Kind, IEnumerable<Guid> ComponentIds, IEnumerable<Guid> ConnectionIds);

/// <summary>A bounded immutable description of an undo entry at command completion.</summary>
public sealed record HistoryEntry(string Description, string MetadataStatus, string? Kind,
    IReadOnlyList<Guid> ComponentIds, IReadOnlyList<Guid> ConnectionIds,
    IReadOnlyList<Guid>? EditScope, bool Truncated);

/// <summary>One completed command or scope transition, ordered by sequence within a history generation.</summary>
public sealed record EditingEvent(long Sequence, DateTimeOffset Timestamp, string Action,
    HistoryEntry Entry, int UndoDepth, int RedoDepth, IReadOnlyList<Guid>? ScopeAfter);
