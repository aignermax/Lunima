using CAP_Core.Analysis.LogicAnalysis;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Logic;

/// <summary>Compact, agent-readable forms of truth tables and logic networks.</summary>
public static class LogicDescriber
{
    /// <summary>One entry per input combination: input bits, output bits and output powers.</summary>
    public static IReadOnlyList<object> Rows(TruthTable table) =>
        table.Rows.Select(row => (object)new
        {
            Inputs = Bits(table.InputPinNames, row.InputBits),
            Outputs = table.OutputPinNames.ToDictionary(o => o, o => row.Outputs[o].IsOne ? 1 : 0),
            Powers = table.OutputPinNames.ToDictionary(o => o, o => Math.Round(row.Outputs[o].Power, 4)),
        }).ToList();

    /// <summary>Lists longer than this are only counted unless the caller asks for details.</summary>
    private const int ListLimit = 50;

    /// <summary>The structure of a built network: signals, gates, registers and timing.</summary>
    public static object Network(LogicNetworkEvaluator network, bool detailed = false) => new
    {
        Inputs = network.InputPinNames,
        PrimaryOutputs = PrimaryOutputs(network),
        OutputCount = network.OutputPinNames.Count,
        Outputs = detailed || network.OutputPinNames.Count <= ListLimit ? network.OutputPinNames : null,
        GateCount = network.Gates.Count,
        Gates = detailed || network.Gates.Count <= ListLimit
            ? network.Gates.Select(g => new { Id = network.GateLabelOf(g.Key), Inputs = g.Value.InputPinNames, Outputs = g.Value.OutputPinNames }).ToList()
            : null,
        Registers = Registers(network),
        CriticalPathPs = Math.Round(network.CriticalPathDelayPicoseconds, 2),
        CriticalPath = network.CriticalPathGateIds.Select(network.GateLabelOf).ToList(),
        FanOutWarnings = network.FanOutWarnings.Select(FanOutWarning).ToList(),
    };

    /// <summary>
    /// One fan-out site as structured data: the driver, its loads and the per-branch level
    /// verdict against each load's threshold. <c>split_loss_db</c> is null when a link passes no
    /// light at all, because JSON has no infinity.
    /// </summary>
    public static object FanOutWarning(LogicFanOutWarning warning) => new
    {
        Driver = warning.DriverDisplayName,
        IsNetworkInput = warning.IsNetworkInputSignal,
        Link = warning.LinkDisplayName,
        LoadCount = warning.LoadCount,
        DriverPowerOne = Math.Round(warning.Levels.DriverPowerOne, 4),
        BranchPower = Math.Round(warning.Levels.BranchPower, 4),
        SplitLossDb = double.IsFinite(warning.Levels.SplitLossDb)
            ? Math.Round(warning.Levels.SplitLossDb, 2)
            : (double?)null,
        Branches = warning.Levels.Branches.Select(b => new
        {
            Load = b.LoadName,
            Threshold = Math.Round(b.Threshold, 4),
            b.ReadsAsOne,
        }).ToList(),
    };

    /// <summary>
    /// The outputs named as signals (e.g. <c>S0</c>, <c>Cout</c>); unwired gate pins appear as
    /// <c>gate.pin</c> and are internal nodes. All outputs when none is named.
    /// </summary>
    public static IReadOnlyList<string> PrimaryOutputs(LogicNetworkEvaluator network)
    {
        var named = network.OutputPinNames.Where(n => !n.Contains('.')).ToList();
        return named.Count > 0 ? named : network.OutputPinNames;
    }

    /// <summary>Committed register outputs as <c>gate.pin</c> → bit.</summary>
    public static IReadOnlyDictionary<string, int> Registers(LogicNetworkEvaluator network) =>
        network.RegisterState.ToDictionary(r => network.FormatPin(r.Key), r => r.Value ? 1 : 0);

    /// <summary>Bits as 0/1 in the given order.</summary>
    public static IReadOnlyDictionary<string, int> Bits(IEnumerable<string> names, IReadOnlyDictionary<string, bool> bits) =>
        names.ToDictionary(n => n, n => bits.TryGetValue(n, out var b) && b ? 1 : 0);
}
