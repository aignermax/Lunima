using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;

namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>One logic gate of a design: its group, its network identity and its display label.</summary>
/// <param name="Group">The gate group (a group carrying a persisted pin assignment).</param>
/// <param name="GateId">
/// The network identity: the group's <see cref="Component.Identifier"/>, prefixed by the
/// identifiers of the plain groups it is nested in (<c>&lt;topId&gt;/&lt;…&gt;/&lt;gateId&gt;</c>).
/// Identifiers are only unique per scope, so the path keeps two instances of one cell apart.
/// </param>
/// <param name="Label">
/// The display label: the group-name path (<c>CELL0/REG00</c>). Names may repeat — a pasted
/// gate, two library gates — so a further gate of an already used label reads <c>NAND#2</c>.
/// </param>
public sealed record LogicGateRef(ComponentGroup Group, string GateId, string Label);

/// <summary>
/// Finds the logic gates of a design, the single source of gate identity for the logic
/// network, the gate view and the canvas badges. A group carrying a persisted
/// <see cref="TruthTablePinAssignment"/> is a gate and its subtree is its own behaviour;
/// a plain group (a hierarchical cell instance) is descended into, and each of its
/// pin-bound frozen internal paths becomes a virtual connection — the intra-cell wiring
/// of a hierarchical design lives frozen inside the cell, never live on the canvas.
/// Gates are identified by identifier, never by name: names only label them.
/// </summary>
public static class LogicGateCollector
{
    /// <summary>Separates a repeated label from its number (<c>NAND#2</c>).</summary>
    public const char DuplicateSeparator = '#';

    private const int FirstDuplicateSuffix = 2;

    /// <summary>Collects every gate of a design, in depth-first design order.</summary>
    /// <param name="components">The design's top-level components.</param>
    public static IReadOnlyList<LogicGateRef> Collect(IEnumerable<Component> components) =>
        Collect(components, new List<WaveguideConnection>());

    /// <summary>
    /// Collects every gate of a design and the frozen internal paths of the plain groups
    /// the gates nest in, as virtual connections.
    /// </summary>
    internal static IReadOnlyList<LogicGateRef> Collect(
        IEnumerable<Component> components, ICollection<WaveguideConnection> internalWires)
    {
        ArgumentNullException.ThrowIfNull(components);
        var found = new List<(ComponentGroup Group, string Id, string Name)>();
        Walk(components, null, null, found, internalWires);
        var ids = MakeUnique(found.Select(gate => gate.Id).ToList());
        var labels = MakeUnique(found.Select(gate => gate.Name).ToList());
        return found.Select((gate, index) => new LogicGateRef(gate.Group, ids[index], labels[index])).ToList();
    }

    /// <summary>
    /// Makes a list of names unique without touching the first occurrence of each: every
    /// further occurrence gets the first free <c>&lt;name&gt;#&lt;n&gt;</c>, skipping names
    /// another entry already carries, so a suffix never shadows a real name.
    /// </summary>
    /// <param name="names">The names, in order.</param>
    /// <returns>The unique names, index-aligned with <paramref name="names"/>.</returns>
    public static IReadOnlyList<string> MakeUnique(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var taken = names.ToHashSet(StringComparer.Ordinal);
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>(names.Count);
        foreach (var name in names)
        {
            if (assigned.Add(name))
            {
                result.Add(name);
                continue;
            }
            var suffix = FirstDuplicateSuffix;
            while (taken.Contains(Suffixed(name, suffix)) || !assigned.Add(Suffixed(name, suffix)))
                suffix++;
            result.Add(Suffixed(name, suffix));
        }
        return result;
    }

    private static string Suffixed(string name, int suffix) => $"{name}{DuplicateSeparator}{suffix}";

    private static void Walk(
        IEnumerable<Component> components,
        string? idPath,
        string? namePath,
        ICollection<(ComponentGroup, string, string)> gates,
        ICollection<WaveguideConnection> internalWires)
    {
        foreach (var group in components.OfType<ComponentGroup>())
        {
            var groupId = idPath == null ? group.Identifier : $"{idPath}/{group.Identifier}";
            var groupName = namePath == null ? group.GroupName : $"{namePath}/{group.GroupName}";
            if (group.TruthTablePinAssignment != null)
            {
                gates.Add((group, groupId, groupName));
                continue;
            }
            foreach (var frozenPath in group.InternalPaths)
            {
                if (frozenPath.StartPin != null && frozenPath.EndPin != null)
                    internalWires.Add(ToVirtualConnection(frozenPath));
            }
            Walk(group.ChildComponents, groupId, groupName, gates, internalWires);
        }
    }

    /// <summary>Wraps one frozen group-internal path as a connection between its endpoint pins.</summary>
    private static WaveguideConnection ToVirtualConnection(FrozenWaveguidePath path)
    {
        var connection = new WaveguideConnection
        {
            StartPin = path.StartPin!,
            EndPin = path.EndPin!,
            PropagationLossDbPerCm = path.PropagationLossDbPerCm,
            ExcessBendLossDbPer90Deg = path.ExcessBendLossDbPer90Deg,
            BendLoss = path.ResolveBendLoss(),
        };
        connection.RestoreCachedPath(path.Path);
        return connection;
    }
}
