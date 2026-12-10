using System.Collections.Immutable;
using System.Numerics;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>A coherent field in sqrt(mW) and its unthresholded absolute power in mW.</summary>
public sealed record PassiveGateOutput(Complex Field, double PowerMilliwatts);

/// <summary>One isolated solve; generic model evidence, not hardware calibration or cascadability certification.</summary>
public sealed record PassiveGateResult(string GroupName, int WavelengthNm,
    ImmutableDictionary<string, PassiveGateOutput> Outputs)
{
    /// <summary>Provenance of the simulated levels.</summary>
    public string Source => "generic";
}
