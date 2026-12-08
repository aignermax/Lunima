using System.Collections.Immutable;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.TimeDomainSimulation;

namespace CAP_Core.Analysis.EyeDiagram;

public sealed record EyeAnalysisOutcome(EyeHistogram? Histogram, EyeMetrics? Metrics, string? Error,
    string? Warning, ImmutableArray<PassivityWarning> PassivityWarnings)
{
    /// <summary>Captured power and receiver assumptions behind the reported waveform metrics.</summary>
    public EyeReceiverAssumptions? Receiver { get; init; }
}

/// <summary>Detached PRBS, optical and receiver inputs for one eye calculation.</summary>
public sealed record EyeAnalysisRequest(TransientCircuitSnapshot Circuit, TransientExcitationSnapshot Excitation,
    double BitRateHz, PrbsOrder PrbsOrder, double ThresholdRelative, ImmutableHashSet<Guid>? DesignatedPinIds,
    bool HasMultipleCandidates, EyeTraceMessages Messages)
{
    /// <summary>Explicit resolved receiver; otherwise resolved per selected output.</summary>
    public CAP_Core.LightCalculation.Photodetection.PhotodetectorDescription? Detector { get; init; }

    /// <summary>Detached detector assumptions keyed by output flow ID.</summary>
    public ImmutableDictionary<Guid, CAP_Core.LightCalculation.Photodetection.PhotodetectorDescription> Detectors { get; init; }
        = ImmutableDictionary<Guid, CAP_Core.LightCalculation.Photodetection.PhotodetectorDescription>.Empty;

    public EyeAnalysisOutcome Solve(CancellationToken cancellationToken = default,
        Func<ISystemMatrixBuilder, ISystemMatrixBuilder>? decorateBuilder = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var warnings = new TransientWarningCollector();
        var simulator = Circuit.CreateSimulator(warnings.Add, decorateBuilder);
        const double center = TimeDomainSimulator.DefaultCenterWavelengthNm;
        const double span = TimeDomainSimulator.DefaultSpanNm;
        const int frequencyPoints = TimeDomainSimulator.DefaultNPoints;
        var sweep = TimeSignalDefinition.FromWavelengthSweep(center, span, frequencyPoints);
        var plan = EyeSimulationPlan.Create(BitRateHz, sweep.SampleRateHz, PrbsGenerator.PatternLength(PrbsOrder));
        var bits = PrbsGenerator.GenerateBits(PrbsOrder, plan.BitCount);
        var time = new TimeSignalDefinition(sweep.SampleRateHz, plan.TotalSamples);
        var signals = new Dictionary<Guid, double[]>();
        double peakPower = 0;
        foreach (var source in Excitation.Sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            peakPower = Math.Max(peakPower, source.AmplitudeSqrtWatts * source.AmplitudeSqrtWatts);
            signals[source.FlowId] = PrbsGenerator.ToNrzSamples(bits, plan.SamplesPerBit, source.AmplitudeSqrtWatts);
        }
        EyeAnalysisOutcome Error(string? message) => new(null, null, message, null, warnings.ToImmutable());
        if (signals.Count == 0)
            return Error(Excitation.OutputPinIds.Count > 0
                ? "No laser is switched on \u2014 turn the laser on at your input coupler."
                : "No light source found \u2014 place an input coupler (e.g. a grating/edge coupler).");
        var result = simulator.Run(signals, time, center, span, frequencyPoints, Excitation.CreatePhaseNoise(), cancellationToken, Excitation);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.PinTraces.Count == 0)
            return Error("The circuit produced no output traces \u2014 connect an output path from the light source to a detector/output.");
        var selection = EyeTracePolicy.Select(result, Excitation.OutputPinIds, DesignatedPinIds,
            HasMultipleCandidates, peakPower, Messages);
        if (selection.Trace == null) return Error(selection.Error);
        var selectedPin = result.PinTraces.First(pair => ReferenceEquals(pair.Value, selection.Trace)).Key;
        var detector = Detector ?? Detectors.GetValueOrDefault(selectedPin)
            ?? CAP_Core.LightCalculation.Photodetection.PhotodetectorResolver.Generic;
        var noise = new NoiseModel { Detector = detector, BandwidthHz = 0.75 * BitRateHz, RinDbPerHz = result.RinDbPerHz[selectedPin] };
        var plotTrace = ReceiverNoiseTrace.Apply(selection.Trace, noise);
        var timeBins = Math.Min(EyeDiagramBuilder.DefaultTimeBins, plan.SamplesPerBit);
        var histogram = EyeDiagramBuilder.Build(plotTrace, time.SampleRateHz, plan.BitPeriodSeconds, timeBins);
        // Classify the noiseless signal; plot noise can exceed both signal levels.
        var minimum = selection.Trace.Min();
        var maximum = selection.Trace.Max();
        var threshold = minimum + ThresholdRelative * (maximum - minimum);
        var metrics = BerEstimator.Estimate(selection.Trace, time.SampleRateHz, plan.BitPeriodSeconds, threshold, noise, timeBins);
        cancellationToken.ThrowIfCancellationRequested();
        return new(histogram, metrics, null, selection.Warning, warnings.ToImmutable())
        {
            Receiver = new(selectedPin, selection.Trace.Average(), maximum, noise)
        };
    }
}

public interface IEyeAnalysisRunner
{
    Task<EyeAnalysisOutcome> RunAsync(EyeAnalysisRequest request, CancellationToken cancellationToken);
}

public sealed class EyeAnalysisRunner : IEyeAnalysisRunner
{
    public Task<EyeAnalysisOutcome> RunAsync(EyeAnalysisRequest request, CancellationToken cancellationToken)
        => Task.Run(() => request.Solve(cancellationToken), cancellationToken);
}
