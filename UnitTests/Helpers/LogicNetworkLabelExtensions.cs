using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.GateView;

namespace UnitTests.Helpers;

/// <summary>
/// Lets tests address the gates of an assembled logic network by name: the network keys
/// its gates by group identifier and only labels them by name.
/// </summary>
public static class LogicNetworkLabelExtensions
{
    /// <summary>The id of the gate carrying <paramref name="nameOrId"/> as id or display label.</summary>
    public static string GateIdOf(this LogicNetworkEvaluator network, string nameOrId)
    {
        if (network.Gates.ContainsKey(nameOrId))
            return nameOrId;
        return network.Gates.Keys.Single(id => network.GateLabelOf(id) == nameOrId);
    }

    /// <summary>The pin of the gate carrying <paramref name="gateName"/>, keyed as the network keys it.</summary>
    public static LogicPinRef PinOf(this LogicNetworkEvaluator network, string gateName, string pinName) =>
        new(network.GateIdOf(gateName), pinName);

    /// <summary>The given gate pins with their gate ids replaced by the gates' display labels.</summary>
    public static IReadOnlyList<LogicPinRef> ByLabel(this LogicNetworkEvaluator network, IEnumerable<LogicPinRef> pins) =>
        pins.Select(pin => new LogicPinRef(network.GateLabelOf(pin.GateId), pin.PinName)).ToList();

    /// <summary>The gate-view node labelled <paramref name="gateLabel"/>.</summary>
    public static GateViewNode NodeLabeled(this GateViewGraph graph, string gateLabel) =>
        graph.Nodes.Single(node => node.Label == gateLabel);

    /// <summary>The pin of the gate-view node labelled <paramref name="gateLabel"/>, keyed as the graph keys it.</summary>
    public static LogicPinRef PinOf(this GateViewGraph graph, string gateLabel, string pinName) =>
        new(graph.NodeLabeled(gateLabel).GateId, pinName);
}