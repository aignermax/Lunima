using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;

namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>
/// Gives the gates of a pasted group their own signal names, so the copy is a separate
/// circuit: its outputs never collide with the original's taps (<c>S</c> → <c>S_2</c>) and
/// its named inputs become toggles of their own instead of silently sharing the original's.
/// One rename map spans a whole paste, so pins that shared a signal inside the copied
/// selection still share the renamed one.
/// </summary>
public static class PastedGateSignalRenamer
{
    /// <summary>Every input and output signal name the gates of a design carry.</summary>
    /// <param name="components">The design's top-level components.</param>
    public static HashSet<string> SignalNamesOf(IEnumerable<Component> components)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gate in LogicGateCollector.Collect(components))
        {
            var assignment = gate.Group.TruthTablePinAssignment!;
            names.UnionWith(assignment.InputSignalNames?.Values ?? Enumerable.Empty<string>());
            names.UnionWith(assignment.OutputSignalNames?.Values ?? Enumerable.Empty<string>());
        }
        return names;
    }

    /// <summary>
    /// Renames every signal name of the gates in <paramref name="pasted"/> (the group itself
    /// and nested gates) to a free copy name.
    /// </summary>
    /// <param name="pasted">The freshly cloned group, not yet sharing objects with the original.</param>
    /// <param name="takenNames">Signal names in use; the new names are added.</param>
    /// <param name="renames">Old → new names of this paste; reused and extended.</param>
    public static void Rename(ComponentGroup pasted, ISet<string> takenNames, IDictionary<string, string> renames)
    {
        ArgumentNullException.ThrowIfNull(pasted);
        foreach (var gate in LogicGateCollector.Collect(new Component[] { pasted }))
        {
            var assignment = gate.Group.TruthTablePinAssignment!;
            assignment.InputSignalNames = Renamed(assignment.InputSignalNames, takenNames, renames);
            assignment.OutputSignalNames = Renamed(assignment.OutputSignalNames, takenNames, renames);
        }
    }

    private static Dictionary<string, string>? Renamed(
        IReadOnlyDictionary<string, string>? signalNames, ISet<string> takenNames, IDictionary<string, string> renames)
    {
        if (signalNames == null)
            return null;
        var result = new Dictionary<string, string>(signalNames.Count);
        foreach (var (pin, name) in signalNames)
        {
            if (!renames.TryGetValue(name, out var renamed))
            {
                renamed = ComponentNameGenerator.GenerateNumberedName(
                    name, takenNames, ComponentNameGenerator.SignalNameSeparator);
                renames[name] = renamed;
                takenNames.Add(renamed);
            }
            result[pin] = renamed;
        }
        return result;
    }
}
