using System.Collections.Immutable;
using System.Numerics;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>A generic-model value with its explicit assumption; never a foundry qualification.</summary>
public sealed record ReportValue<T>(T Value, string Assumption)
{
    /// <summary>Configured or derived generic model evidence.</summary>
    public string Source => "generic";
}

/// <summary>Explicit coherent low/high launches in sqrt(mW) for one physical primary port.</summary>
public sealed record PassiveLogicLaunch(ReportValue<Complex> Zero, ReportValue<Complex> One);

/// <summary>One evaluated vector and its ideal lookup expectation at one output.</summary>
public sealed record PassiveLogicSample(ImmutableDictionary<string, bool> Inputs, bool ExpectedOne,
    ReportValue<Complex> Field, ReportValue<double> PowerMilliwatts, ReportValue<double> MarginDb,
    bool Failed, string Cause, ImmutableDictionary<string, ReportValue<double>> ControlPowerMilliwatts,
    ImmutableDictionary<string, ReportValue<double>> SinglePathLossDb);

/// <summary>Worst margin in a nonempty expected-bit class; null classes mean no evaluated coverage.</summary>
public sealed record PassiveLogicLevel(ReportValue<int> Count, ReportValue<double> MinimumMilliwatts,
    ReportValue<double> MaximumMilliwatts, ReportValue<double> WorstMarginDb);

/// <summary>Raw levels, explicit threshold conversion and local failure evidence for a gate output.</summary>
public sealed record PassiveLogicOutput(LogicPinRef Pin, ReportValue<int> Depth,
    ReportValue<double> NormalizedThreshold, ReportValue<double> ThresholdMilliwatts,
    ImmutableArray<PassiveLogicSample> Samples, PassiveLogicLevel? Zero, PassiveLogicLevel? One,
    string DominantCause);

/// <summary>A directed model coefficient, not an additive network loss in a coherent multipath circuit.</summary>
public sealed record PassiveLogicContribution(string From, string To, string Kind,
    ReportValue<double> LossDb, string Description);

/// <summary>Complete bounded evaluation; absence of failure is limited to the reported input coverage.</summary>
public sealed record PassiveLogicReport(ReportValue<int> WavelengthNm,
    ImmutableDictionary<LogicPinRef, string> PrimarySignals,
    ReportValue<int> EvaluatedCombinations, ReportValue<BigInteger> PossibleCombinations, bool Exhaustive,
    ReportValue<double> ReferencePowerMilliwatts,
    ImmutableDictionary<LogicPinRef, PassiveLogicLaunch> Launches,
    ImmutableDictionary<LogicPinRef, ReportValue<Complex>> Biases,
    ImmutableArray<PassiveLogicOutput> Outputs, LogicPinRef WeakestOutput,
    ReportValue<double> WeakestMarginDb, ReportValue<int>? FirstFailureDepth,
    ImmutableArray<PassiveLogicContribution> Contributions)
{
    /// <summary>Both ideal lookup and physical verdict use configured generic models.</summary>
    public string Source => "generic";

    /// <summary>No absolute calibration or hardware cascadability is inferred.</summary>
    public string Limitation => "Generic coherent linear models; independent launches at named-signal copies; " +
        "stored normalized thresholds scaled by the explicit reference power, not receiver sensitivity. " +
        "Unknown/mixed causes are not inferred from final power. No level restoration.";
}
