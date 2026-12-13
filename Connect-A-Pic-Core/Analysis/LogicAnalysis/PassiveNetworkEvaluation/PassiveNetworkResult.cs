using System.Collections.Immutable;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Raw fields and powers at one gate boundary, without Boolean restoration.</summary>
public sealed record PassiveNetworkGateResult(string GateId,
    ImmutableDictionary<string, PassiveGateOutput> Inputs,
    ImmutableDictionary<string, PassiveGateOutput> Biases,
    ImmutableDictionary<string, PassiveGateOutput> Outputs)
{
    /// <summary>Configured passive model coefficients, without foundry qualification.</summary>
    public string Source => "generic";
}

/// <summary>A completed coherent steady-state evaluation (feedback included), ordered by logical gate dependencies.</summary>
public sealed record PassiveNetworkResult(int WavelengthNm,
    ImmutableArray<PassiveNetworkGateResult> Gates,
    ImmutableDictionary<LogicPinRef, PassiveGateOutput> PrimaryOutputs)
{
    /// <summary>No foundry qualification is inferred from configured component coefficients.</summary>
    public string Source => "generic";

    /// <summary>Physical assumptions of this additional absolute-power view.</summary>
    public string Assumption => "Configured linear passive S-matrices and persisted route loss/phase; " +
        "coherent fields in sqrt(mW), bidirectional connected ports and matched unused ports, independent explicit " +
        "primary launches and biases. No level restoration or logic-validity verdict.";
}
