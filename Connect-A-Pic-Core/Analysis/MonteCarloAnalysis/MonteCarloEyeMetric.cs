using System.Collections.Immutable;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Photodetection;
using CAP_Core.LightCalculation.TimeDomainSimulation;

namespace CAP_Core.Analysis.MonteCarloAnalysis;

/// <summary>
/// Monte Carlo eye height in watts, using a noiseless decision threshold and captured receiver noise.
/// </summary>
public sealed class MonteCarloEyeMetric
{
    /// <summary>Explicit resolved receiver; otherwise resolved per selected output.</summary>
    public CAP_Core.LightCalculation.Photodetection.PhotodetectorDescription? Detector { get; init; }

    /// <summary>Detached detector assumptions keyed by output flow ID.</summary>
    public ImmutableDictionary<Guid, PhotodetectorDescription> Detectors { get; init; }
        = ImmutableDictionary<Guid, PhotodetectorDescription>.Empty;

    private const double BitRateHz = 25e9;
    private readonly TransientCircuitSnapshot _circuit;
    private readonly TransientExcitationSnapshot _excitation;
    private readonly ImmutableHashSet<Guid>? _designated;
    private readonly bool _multiple;
    private readonly EyeTraceMessages _messages;
    private readonly string _noLaserMessage;

    public MonteCarloEyeMetric(TransientCircuitSnapshot circuit, TransientExcitationSnapshot excitation,
        IEnumerable<Guid>? designatedPinIds, bool hasMultipleCandidates, EyeTraceMessages messages,
        string noLaserMessage)
    {
        _circuit = circuit;
        _excitation = excitation;
        _designated = designatedPinIds?.ToImmutableHashSet();
        _multiple = hasMultipleCandidates;
        _messages = messages;
        _noLaserMessage = noLaserMessage;
    }

    /// <summary>Constructs fresh private matrices for this sample and its worker-owned decorator.</summary>
    public double Solve(CancellationToken cancellationToken = default,
        Func<ISystemMatrixBuilder, ISystemMatrixBuilder>? decorateBuilder = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var simulator = _circuit.CreateSimulator(decorateBuilder: decorateBuilder);
        var sweep = TimeSignalDefinition.FromWavelengthSweep(TimeDomainSimulator.DefaultCenterWavelengthNm,
            TimeDomainSimulator.DefaultSpanNm, TimeDomainSimulator.DefaultNPoints);
        var plan = EyeSimulationPlan.Create(BitRateHz, sweep.SampleRateHz, PrbsGenerator.PatternLength(PrbsOrder.Prbs7));
        var bits = PrbsGenerator.GenerateBits(PrbsOrder.Prbs7, plan.BitCount);
        var time = new TimeSignalDefinition(sweep.SampleRateHz, plan.TotalSamples);
        var signals = new Dictionary<Guid, double[]>();
        double peak = 0;
        foreach (var source in _excitation.Sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            peak = Math.Max(peak, source.AmplitudeSqrtWatts * source.AmplitudeSqrtWatts);
            signals[source.FlowId] = PrbsGenerator.ToNrzSamples(bits, plan.SamplesPerBit, source.AmplitudeSqrtWatts);
        }
        if (signals.Count == 0) throw new InvalidOperationException(_noLaserMessage);
        var result = simulator.Run(signals, time, TimeDomainSimulator.DefaultCenterWavelengthNm,
            TimeDomainSimulator.DefaultSpanNm, TimeDomainSimulator.DefaultNPoints,
            _excitation.CreatePhaseNoise(), cancellationToken, _excitation);
        cancellationToken.ThrowIfCancellationRequested();
        var selected = EyeTracePolicy.Select(result, _excitation.OutputPinIds, _designated, _multiple, peak, _messages);
        if (selected.Trace == null) throw new InvalidOperationException(selected.Error);
        var selectedPin = result.PinTraces.First(pair => ReferenceEquals(pair.Value, selected.Trace)).Key;
        var detector = Detector ?? Detectors.GetValueOrDefault(selectedPin) ?? PhotodetectorResolver.Generic;
        var height = EstimateEyeHeight(selected.Trace, time.SampleRateHz, plan, detector, result.RinDbPerHz[selectedPin]);
        cancellationToken.ThrowIfCancellationRequested();
        return height;
    }

    private double EstimateEyeHeight(double[] trace, double sampleRateHz, EyeSimulationPlan plan, PhotodetectorDescription detector, double rinDbPerHz)
    {
        var bins = Math.Min(EyeDiagramBuilder.DefaultTimeBins, plan.SamplesPerBit);
        var histogram = EyeDiagramBuilder.Build(trace, sampleRateHz, plan.BitPeriodSeconds, bins);
        var threshold = histogram.MinAmplitude + 0.5 * (histogram.MaxAmplitude - histogram.MinAmplitude);
        var noise = new NoiseModel { Detector = detector, BandwidthHz = 0.75 * BitRateHz, RinDbPerHz = rinDbPerHz };
        return BerEstimator.Estimate(trace, sampleRateHz, plan.BitPeriodSeconds, threshold, noise, bins).EyeHeight;
    }
}
