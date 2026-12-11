using System.Numerics;
using System.Collections.Immutable;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP_Core.LightCalculation.Snapshots;

/// <summary>A source field already resolved from caller-owned laser and injection configuration.</summary>
/// <param name="FlowId">In-flow id of the pin the source injects on.</param>
/// <param name="WavelengthNm">Wavelength of this (sample of the) source.</param>
/// <param name="Field">Normalized field: |Field|² is the injected power in units of the laser's output power.</param>
/// <param name="LaserOutputPowerMw">Absolute power in mW of one normalized unit of this source; its
/// absolute field in √mW is <paramref name="Field"/>·√<paramref name="LaserOutputPowerMw"/>.</param>
/// <param name="NoiseSourceId">Stable laser instance identity; null skips optional RIN propagation.</param>
/// <param name="RinDbPerHz">Laser intensity-noise spectral density in dB/Hz.</param>
public readonly record struct SimulationSourceInput(Guid FlowId, int WavelengthNm, Complex Field,
    double LaserOutputPowerMw = OpticalPower.DefaultLaserMilliwatts,
    string? NoiseSourceId = null, double RinDbPerHz = -145);

/// <summary>Detached simulation input captured at the document mutation boundary.</summary>
public sealed class SimulationInputSnapshot
{
    internal SimulationInputSnapshot(ImmutableArray<Guid> componentIds, ImmutableArray<Guid> connectionIds,
        ImmutableArray<ComponentMatrixSnapshot> components, ImmutableArray<SimulationSourceInput> sources,
        ImmutableDictionary<int, ImmutableArray<SimulationTransfer>> transfers, bool combineIncoherently,
        bool hasDeclaredGain = false)
    {
        ComponentIds = componentIds;
        ConnectionIds = connectionIds;
        Components = components;
        Sources = sources;
        Transfers = transfers;
        CombineIncoherently = combineIncoherently;
        HasDeclaredGain = hasDeclaredGain;
    }
    public ImmutableArray<Guid> ComponentIds { get; }
    public ImmutableArray<Guid> ConnectionIds { get; }
    internal ImmutableArray<ComponentMatrixSnapshot> Components { get; }
    internal ImmutableArray<SimulationSourceInput> Sources { get; }
    internal ImmutableDictionary<int, ImmutableArray<SimulationTransfer>> Transfers { get; }
    internal bool CombineIncoherently { get; }
    internal bool HasDeclaredGain { get; }
}

/// <summary>Completed worker-owned fields and diagnostic matrix.</summary>
/// <param name="Fields">Normalized fields: every laser emits its normalized input power.</param>
/// <param name="SystemMatrix">Diagnostic system matrix of the first wavelength.</param>
/// <param name="AbsoluteFieldsSqrtMw">The same fields in √mW, each source scaled by the square root
/// of its laser output power, so |E|² is in mW. Null only from callers that bypass the solver.</param>
/// <param name="SourceIntensityResponses">Optional per-laser received-power sensitivities for RIN budgets.</param>
public sealed record SimulationSnapshotResult(IReadOnlyDictionary<Guid, Complex> Fields, SMatrix? SystemMatrix,
    IReadOnlyDictionary<Guid, Complex>? AbsoluteFieldsSqrtMw = null,
    IReadOnlyList<SourceIntensityResponse>? SourceIntensityResponses = null);

internal readonly record struct SimulationTransfer(Guid From, Guid To, Complex Value);
