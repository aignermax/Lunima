using System.Runtime.CompilerServices;

namespace CAP.Avalonia.Commands.History;

/// <summary>Bounded in-memory observations; never executes commands or modifies undo stacks.</summary>
public sealed class EditingHistory
{
    /// <summary>Maximum retained events and returned entries per list.</summary>
    public const int Limit = 100;
    /// <summary>Default number of entries returned per list.</summary>
    public const int DefaultLimit = 20;
    /// <summary>Maximum identifiers per field and characters per string.</summary>
    public const int FieldLimit = 100, TextLimit = 256;
    private readonly Queue<EditingEvent> _events = new();
    private ConditionalWeakTable<IUndoableCommand, HistoryEntry> _entries = new();
    private long _sequence;
    private HistoryScopeObserver? _scopeObserver;

    /// <summary>Changes whenever history is cleared, including new/open document.</summary>
    public Guid Generation { get; private set; } = Guid.NewGuid();
    /// <summary>Number of evicted events in this generation.</summary>
    public long DroppedEvents { get; private set; }
    internal int RetainedCount => _events.Count;
    internal IReadOnlyList<Guid>? Scope => _scopeObserver?.Scope;

    /// <summary>Observes the same group navigation used by the interactive canvas and bridge.</summary>
    public void ObserveScope(ViewModels.Canvas.Services.GroupEditService groups, CommandManager commands)
    {
        if (_scopeObserver?.Groups == groups) return;
        _scopeObserver?.Dispose();
        _scopeObserver = new HistoryScopeObserver(groups, commands);
    }

    /// <summary>Releases the canvas navigation subscription.</summary>
    public void DetachScope()
    {
        _scopeObserver?.Dispose();
        _scopeObserver = null;
    }

    internal void Complete(IUndoableCommand command, IUndoableCommand owner, string action,
        IReadOnlyList<Guid>? scope, int undoDepth, int redoDepth)
    {
        var entry = action == "undo" ? CaptureUndo(owner) : Capture(command, scope);
        if (action != "undo")
        {
            var ownerEntry = entry;
            if (!ReferenceEquals(command, owner))
            {
                _entries.TryGetValue(owner, out var previous);
                ownerEntry = Capture(owner, previous?.EditScope ?? scope);
                ownerEntry = ownerEntry with { Truncated = ownerEntry.Truncated || previous?.Truncated == true };
            }
            _entries.Remove(owner);
            _entries.Add(owner, ownerEntry);
        }
        Add(action, entry, undoDepth, redoDepth, Scope);
    }

    internal HistoryEntry Describe(IUndoableCommand command) =>
        _entries.TryGetValue(command, out var entry) ? entry : Capture(command, null, legacy: true);

    private HistoryEntry CaptureUndo(IUndoableCommand command)
    {
        var original = Describe(command);
        if (command is not IHistoryMetadata metadata) return original;
        var edit = metadata.UndoHistoryEdit;
        var entry = Entry(original.Description, !metadata.IsHistoryMetadataComplete ? "partial_unknown"
            : edit == null ? "no_change" : "available", edit, original.EditScope);
        return entry with { Truncated = entry.Truncated || original.Truncated };
    }

    internal static HistoryEntry Capture(IUndoableCommand command, IReadOnlyList<Guid>? scope, bool legacy = false)
    {
        var metadata = legacy ? null : command as IHistoryMetadata;
        var edit = metadata?.HistoryEdit;
        return Entry(command.Description, metadata == null ? "legacy_unknown"
            : !metadata.IsHistoryMetadataComplete ? "partial_unknown" : edit == null ? "no_change" : "available",
            edit, scope);
    }

    internal static HistoryEntry Entry(string description, string status, CommandEdit? edit, IReadOnlyList<Guid>? scope)
    {
        bool truncated = false;
        var text = Bound(description, ref truncated);
        var components = BoundList(edit?.ComponentIds ?? [], ref truncated);
        var connections = BoundList(edit?.ConnectionIds ?? [], ref truncated);
        var boundedScope = scope == null ? null : BoundList(scope, ref truncated);
        var kind = edit == null ? null : Bound(edit.Kind, ref truncated);
        return new(text, status, kind, components, connections, boundedScope, truncated);
    }

    internal void Add(string action, HistoryEntry entry, int undo, int redo, IReadOnlyList<Guid>? after)
    {
        bool truncated = entry.Truncated;
        var boundedAfter = after == null ? null : BoundList(after, ref truncated);
        _events.Enqueue(new(++_sequence, DateTimeOffset.UtcNow, action,
            entry with { Truncated = truncated }, undo, redo, boundedAfter));
        if (_events.Count <= Limit) return;
        _events.Dequeue();
        DroppedEvents++;
    }

    internal IReadOnlyList<EditingEvent> Recent(int limit) => Array.AsReadOnly(_events.TakeLast(limit).ToArray());

    internal void Forget(IUndoableCommand command) => _entries.Remove(command);

    internal void Clear()
    {
        _entries = new();
        _events.Clear();
        _sequence = DroppedEvents = 0;
        Generation = Guid.NewGuid();
    }

    private static IReadOnlyList<Guid> BoundList(IEnumerable<Guid> values, ref bool truncated)
    {
        var items = values.Take(FieldLimit + 1).ToArray();
        if (items.Length > FieldLimit) truncated = true;
        return Array.AsReadOnly(items.Take(FieldLimit).ToArray());
    }

    private static string Bound(string value, ref bool truncated)
    {
        if (value.Length <= TextLimit) return value;
        truncated = true;
        return value[..TextLimit];
    }
}
