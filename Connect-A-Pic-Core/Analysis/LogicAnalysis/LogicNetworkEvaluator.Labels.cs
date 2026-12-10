namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>
/// Display half of <see cref="LogicNetworkEvaluator"/>: an assembled network keys its gates by
/// group identifier (see <see cref="LogicGateCollector"/>) and shows them by name, so every
/// user- or agent-facing text goes through these labels, never through raw gate ids.
/// </summary>
public sealed partial class LogicNetworkEvaluator
{
    /// <summary>The display label of every gate that has one, keyed by gate id.</summary>
    public IReadOnlyDictionary<string, string> GateLabels => _gateLabels;

    /// <summary>The display label of a gate: its name path, or the id itself when it has no label.</summary>
    /// <param name="gateId">The network-local gate id.</param>
    public string GateLabelOf(string gateId) =>
        _gateLabels.TryGetValue(gateId, out var label) ? label : gateId;

    /// <summary>
    /// Resolves the gate a user or agent addresses by name: a gate id, or a display label
    /// (<c>NAND</c>, <c>CELL0/REG00</c>, <c>NAND#2</c>). A name several gates share is
    /// rejected with the labels that tell them apart, never resolved to an arbitrary one.
    /// </summary>
    /// <param name="nameOrId">A gate id or display label.</param>
    /// <returns>The gate id.</returns>
    /// <exception cref="ArgumentException">No gate, or more than one gate, carries the name.</exception>
    public string GateIdOf(string nameOrId)
    {
        ArgumentNullException.ThrowIfNull(nameOrId);
        if (Gates.ContainsKey(nameOrId))
            return nameOrId;
        var sharing = _gateLabels
            .Where(pair => pair.Value == nameOrId || IsSuffixedCopyOf(pair.Value, nameOrId))
            .OrderBy(pair => pair.Value, StringComparer.Ordinal)
            .ToList();
        var exact = sharing.Where(pair => pair.Value == nameOrId).ToList();
        if (exact.Count == 1 && sharing.Count == 1)
            return exact[0].Key;
        if (exact.Count == 1)
            throw new ArgumentException(
                $"Gate name '{nameOrId}' is ambiguous: {sharing.Count} gates share it " +
                $"({string.Join(", ", sharing.Select(pair => pair.Value))}). Address one by its label or rename it.",
                nameof(nameOrId));
        throw new ArgumentException(
            $"No gate is named '{nameOrId}'. Gates: {string.Join(", ", Gates.Keys.Select(GateLabelOf))}.",
            nameof(nameOrId));
    }

    private static bool IsSuffixedCopyOf(string label, string name) =>
        label.Length > name.Length + 1
        && label.StartsWith(name, StringComparison.Ordinal)
        && label[name.Length] == LogicGateCollector.DuplicateSeparator
        && label[(name.Length + 1)..].All(char.IsDigit);

    /// <summary>Renders a gate pin for display as <c>label.pin</c>.</summary>
    /// <param name="pin">The gate pin.</param>
    public string FormatPin(LogicPinRef pin) => $"{GateLabelOf(pin.GateId)}.{pin.PinName}";
}
