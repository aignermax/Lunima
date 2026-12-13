using System.Collections.ObjectModel;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.ViewModels.Canvas;

/// <summary>
/// Maps every logic gate group of a design to the gate id the assembled network uses
/// (issue #1398). The ids come from <see cref="LogicGateCollector"/>, the same source the
/// network is assembled from: a gate is keyed by its group identifier path, never by its
/// name, so a pasted or same-named gate still finds its own group. The canvas renderers
/// resolve badge and marker positions through this map, so nested gates (the RAM's
/// register bits) carry their live chips exactly like top-level ones.
/// </summary>
internal static class LogicGateGroupLocator
{
    /// <summary>
    /// Builds the gate-id → group map of one design: one entry per group with a
    /// persisted pin assignment, nested ones included.
    /// </summary>
    /// <param name="topLevel">The canvas's top-level components.</param>
    /// <returns>Gate id → gate group, in depth-first traversal order.</returns>
    public static Dictionary<string, ComponentGroup> BuildMap(
        ObservableCollection<ComponentViewModel> topLevel) =>
        LogicGateCollector.Collect(topLevel.Select(vm => vm.Component))
            .ToDictionary(gate => gate.GateId, gate => gate.Group);
}
