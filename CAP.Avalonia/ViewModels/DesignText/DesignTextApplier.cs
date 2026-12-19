using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Process;
using CAP_Core.DesignText;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>Outcome of checking or applying design text.</summary>
/// <param name="Applied">True when the canvas changed (one undo step was recorded).</param>
/// <param name="EditCount">Number of edits the text asks for.</param>
/// <param name="Diagnostics">Errors (nothing applied) or warnings (applied, but not everything took effect).</param>
public sealed record DesignTextApplyResult(bool Applied, int EditCount, IReadOnlyList<DesignTextDiagnostic> Diagnostics)
{
    /// <summary>True when any diagnostic blocks applying.</summary>
    public bool HasErrors => Diagnostics.Any(d => d.IsError);
}

/// <summary>
/// Applies edited design text to the canvas: parse, compare with the visible design, check
/// against the live design and execute every edit as ONE history entry through the command
/// manager, so a single undo restores the previous design. On any error, a refused final layout
/// or a step that throws, the canvas ends up untouched and the history unchanged. Runs on the UI thread (it reads and mutates view models).
/// </summary>
public sealed class DesignTextApplier
{
    /// <summary>Undo-history label of an applied text edit.</summary>
    public const string UndoDescription = "Edit design text";

    private readonly DesignCanvasViewModel _canvas;
    private readonly CommandManager _commands;
    private readonly Func<IReadOnlyList<ComponentTemplate>> _templates;
    private readonly Func<PlacementPolicyContext> _placement;

    /// <summary>Creates the applier.</summary>
    /// <param name="canvas">The design canvas.</param>
    /// <param name="commands">The undo history all edits go through.</param>
    /// <param name="templates">The component library (template lookup for new instances).</param>
    /// <param name="placement">The process placement rules in force.</param>
    public DesignTextApplier(DesignCanvasViewModel canvas, CommandManager commands,
        Func<IReadOnlyList<ComponentTemplate>> templates, Func<PlacementPolicyContext> placement)
    {
        _canvas = canvas;
        _commands = commands;
        _templates = templates;
        _placement = placement;
    }

    /// <summary>The visible design as design text.</summary>
    public string Generate()
    {
        var state = DesignTextCanvasReader.Read(_canvas);
        return DesignTextWriter.Write(state.Document, state.Notes);
    }

    /// <summary>Checks the text without touching the canvas.</summary>
    public DesignTextApplyResult Check(string text) => Run(text, execute: false);

    /// <summary>Applies the text as one undo step, or reports why it cannot.</summary>
    public DesignTextApplyResult Apply(string text) => Run(text, execute: true);

    private DesignTextApplyResult Run(string text, bool execute)
    {
        var parsed = DesignTextParser.Parse(text);
        if (!parsed.IsValid)
            return new DesignTextApplyResult(false, 0, parsed.Errors);
        var state = DesignTextCanvasReader.Read(_canvas);
        var changes = DesignTextDiff.Compute(state.Document, parsed.Document!);
        var plan = new DesignTextEditPlanner(_canvas, _templates(), _placement(), dryRun: !execute).Plan(state, changes);
        if (plan.Errors.Count > 0 || !execute || changes.IsEmpty)
            return new DesignTextApplyResult(false, changes.Count, plan.Errors);

        var outcome = DesignTextTransaction.Run(_commands, UndoDescription, plan.Steps,
            () => DesignTextLayoutCheck.Find(_canvas, changes, plan.Components));
        if (outcome.Error is { } error)
            return Failed(changes.Count, DesignTextDiagnostic.Error(0, DesignTextMessages.ApplyFailed, error.Message));
        if (!outcome.Applied)
            return new DesignTextApplyResult(false, changes.Count, outcome.Problems);
        return new DesignTextApplyResult(true, changes.Count, Verify(parsed.Document!));
    }

    private static DesignTextApplyResult Failed(int editCount, DesignTextDiagnostic error) =>
        new(false, editCount, new[] { error });

    /// <summary>
    /// Edits a command declined on its own (a rotation without room, a refused connection):
    /// reported as warnings so the text never claims more than the canvas did.
    /// </summary>
    private IReadOnlyList<DesignTextDiagnostic> Verify(DesignTextDocument desired)
    {
        var remaining = DesignTextDiff.Compute(DesignTextCanvasReader.Read(_canvas).Document, desired);
        var warnings = new List<DesignTextDiagnostic>();
        foreach (var instance in remaining.AddedInstances)
            warnings.Add(DesignTextDiagnostic.Warning(instance.Line, DesignTextMessages.NotApplied, instance.Name));
        foreach (var change in remaining.ChangedInstances)
            warnings.Add(DesignTextDiagnostic.Warning(change.Desired.PlacementLine, DesignTextMessages.NotApplied, change.Desired.Name));
        foreach (var connection in remaining.AddedConnections.Concat(remaining.ChangedBendRadii))
            warnings.Add(DesignTextDiagnostic.Warning(connection.Line, DesignTextMessages.NotApplied, connection.From.ToString()));
        return warnings;
    }
}
