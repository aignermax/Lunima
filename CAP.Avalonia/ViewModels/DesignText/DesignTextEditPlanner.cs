using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_Core.Components.Process;
using CAP_Core.DesignText;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>The existing commands that carry out a change set, or why it cannot be applied.</summary>
/// <param name="Steps">Commands in execution order (empty for a dry run).</param>
/// <param name="Errors">Problems that block applying, with the line of the text entry.</param>
/// <param name="Components">The live component behind every instance name once the steps ran (new parts included).</param>
public sealed record DesignTextPlan(IReadOnlyList<IUndoableCommand> Steps, IReadOnlyList<DesignTextDiagnostic> Errors,
    IReadOnlyDictionary<string, Component> Components);

/// <summary>
/// Turns a <see cref="DesignTextChangeSet"/> into the same commands the canvas uses (place,
/// delete, move, rotate, parameter, connect, disconnect, bend radius) after checking it against
/// the live design: templates, pins, slider ranges, locks, the process placement rules and free
/// space for new parts. Order: disconnect, delete, place, move/rotate/parameters, bend radii,
/// connect. Final footprints of moved parts are checked after execution (<see cref="DesignTextLayoutCheck"/>).
/// A dry run checks everything without building commands (used while the user types).
/// </summary>
internal sealed partial class DesignTextEditPlanner
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly IReadOnlyList<ComponentTemplate> _templates;
    private readonly PlacementPolicyContext _placement;
    private readonly bool _dryRun;
    private readonly List<IUndoableCommand> _steps = new();
    private readonly List<DesignTextDiagnostic> _errors = new();
    private readonly Dictionary<string, IReadOnlyCollection<string>> _pinNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Component> _components = new(StringComparer.Ordinal);
    private bool _precheckSingleMove;

    /// <summary>Creates a planner for one apply.</summary>
    public DesignTextEditPlanner(DesignCanvasViewModel canvas, IReadOnlyList<ComponentTemplate> templates,
        PlacementPolicyContext placement, bool dryRun)
    {
        _canvas = canvas;
        _templates = templates;
        _placement = placement;
        _dryRun = dryRun;
    }

    /// <summary>Plans the change set against the canvas state it was computed from.</summary>
    public DesignTextPlan Plan(DesignTextCanvasState state, DesignTextChangeSet changes)
    {
        _errors.AddRange(changes.Errors);
        _precheckSingleMove = _dryRun && changes.AddedInstances.Count == 0 && changes.RemovedInstances.Count == 0
            && changes.ChangedInstances.Count(c => c.Moved || c.Rotated) == 1;
        foreach (var (name, vm) in state.Components)
        {
            _components[name] = vm.Component;
            _pinNames[name] = vm.Component.PhysicalPins.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        }
        foreach (var connection in changes.RemovedConnections)
            Add(() => new DeleteConnectionCommand(_canvas, state.Connections[connection.Key]));
        foreach (var instance in changes.RemovedInstances)
            PlanRemove(state.Components[instance.Name], instance);
        foreach (var instance in changes.AddedInstances)
            PlanPlace(instance);
        foreach (var change in changes.ChangedInstances)
            PlanChange(state.Components[change.Desired.Name], change);
        foreach (var connection in changes.ChangedBendRadii)
            PlanBendRadius(connection);
        foreach (var connection in changes.AddedConnections)
            PlanConnect(connection);
        return new DesignTextPlan(_errors.Count == 0 ? _steps : Array.Empty<IUndoableCommand>(), _errors, _components);
    }

    private void PlanRemove(ComponentViewModel vm, DesignTextInstance instance)
    {
        if (vm.IsLocked)
        {
            Error(instance.Line, DesignTextMessages.Locked, instance.Name);
            return;
        }
        _components.Remove(instance.Name);
        _pinNames.Remove(instance.Name);
        Add(() => new DeleteComponentCommand(_canvas, vm));
    }

    private void PlanChange(ComponentViewModel vm, DesignTextInstanceChange change)
    {
        var want = change.Desired;
        if (vm.IsLocked)
        {
            Error(want.PlacementLine, DesignTextMessages.Locked, want.Name);
            return;
        }
        var turns = change.Rotated ? QuarterTurnsBetween(change.Current.Rotation, want.Rotation, want.PlacementLine) : 0;
        for (var i = 0; i < (turns ?? 0); i++)
            Add(() => new RotateComponentCommand(_canvas, vm));
        if (_precheckSingleMove && turns is int quarter && (change.Moved || change.Rotated))
            PrecheckFootprint(vm, want, quarter);
        // Rotation keeps the top-left corner, so the move after it lands exactly on (x, y).
        if (change.Moved || change.Rotated)
            Add(() => new MoveComponentCommand(_canvas, vm, vm.X, vm.Y, want.X, want.Y));
        foreach (var (number, value) in change.Settings)
        {
            if (CheckSlider(vm.Component, want, number, value) is { } slider)
                Add(() => new SetSliderValueCommand(vm, slider, value));
        }
    }

    /// <summary>
    /// While typing, a lone move is checked against the current layout right away; anything more
    /// (parts trading places) is judged on the final layout when applying.
    /// </summary>
    private void PrecheckFootprint(ComponentViewModel vm, DesignTextInstance want, int turns)
    {
        var (width, height) = turns % 2 == 1 ? (vm.Height, vm.Width) : (vm.Width, vm.Height);
        if (!_canvas.CanPlaceComponent(want.X, want.Y, width, height, vm))
            Error(want.PlacementLine, DesignTextMessages.NoRoom, want.Name);
    }

    private void PlanBendRadius(DesignTextConnection connection)
    {
        if (ResolvePin(connection.From, connection.Line) is { } start && ResolvePin(connection.To, connection.Line) is { } end)
            Add(() => new SetConnectionBendRadiusCommand(_canvas, start, end, connection.BendRadius!.Value));
    }

    private void PlanConnect(DesignTextConnection connection)
    {
        var start = ResolvePin(connection.From, connection.Line);
        var end = ResolvePin(connection.To, connection.Line);
        if (_dryRun || start == null || end == null)
            return;
        _steps.Add(new CreateConnectionCommand(_canvas, start, end));
        if (connection.BendRadius is double radius)
            _steps.Add(new SetConnectionBendRadiusCommand(_canvas, start, end, radius));
    }

    /// <summary>
    /// The pin behind an <c>instance,port</c> reference. Returns null on error and, in a dry run,
    /// also for a valid pin of a not-yet-placed instance (no live pin exists yet).
    /// </summary>
    private PhysicalPin? ResolvePin(DesignTextPort port, int line)
    {
        if (_unresolved.Contains(port.Instance))
            return null; // the instance already reported why it cannot be placed
        if (!_pinNames.TryGetValue(port.Instance, out var pins))
        {
            Error(line, DesignTextMessages.UnknownInstance, port.Instance);
            return null;
        }
        if (!pins.Contains(port.Port))
        {
            Error(line, DesignTextMessages.UnknownPin, port.ToString());
            return null;
        }
        return _components.TryGetValue(port.Instance, out var component)
            ? component.PhysicalPins.First(p => p.Name == port.Port)
            : null;
    }

    private Slider? CheckSlider(Component component, DesignTextInstance instance, int number, double value)
    {
        var slider = component.GetSlider(number);
        if (slider == null)
            Error(instance.Line, DesignTextMessages.UnknownSlider, instance.Name, number);
        else if (value < slider.MinValue || value > slider.MaxValue)
            Error(instance.Line, DesignTextMessages.SliderRange, instance.Name, value, slider.MinValue, slider.MaxValue);
        else
            return slider;
        return null;
    }

    private int? QuarterTurnsBetween(double from, double to, int line)
    {
        var delta = DesignTextDiff.Normalize(to - from);
        var turns = Math.Round(delta / 90);
        if (DesignTextDiff.Same(turns * 90, delta))
            return (int)turns % 4;
        Error(line, DesignTextMessages.BadRotation, to);
        return null;
    }

    private void Add(Func<IUndoableCommand> step)
    {
        if (!_dryRun)
            _steps.Add(step());
    }

    private void Error(int line, string key, params object[] args) =>
        _errors.Add(DesignTextDiagnostic.Error(line, key, args));
}
