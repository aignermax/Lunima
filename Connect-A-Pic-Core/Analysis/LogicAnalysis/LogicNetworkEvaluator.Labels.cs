namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>
/// Display half of <see cref="LogicNetworkEvaluator"/>: an assembled network keys its gates by
/// group identifier (see <see cref="LogicGateCollector"/>) and shows them by name, so every
/// user- or agent-facing text goes through these labels, never through raw gate ids.
/// </summary>
public sealed partial class LogicNetworkEvaluator
{
    /// <summary>The display label of a gate: its name path, or the id itself when it has no label.</summary>
    /// <param name="gateId">The network-local gate id.</param>
    public string GateLabelOf(string gateId) =>
        _gateLabels.TryGetValue(gateId, out var label) ? label : gateId;

    /// <summary>Renders a gate pin for display as <c>label.pin</c>.</summary>
    /// <param name="pin">The gate pin.</param>
    public string FormatPin(LogicPinRef pin) => $"{GateLabelOf(pin.GateId)}.{pin.PinName}";
}
