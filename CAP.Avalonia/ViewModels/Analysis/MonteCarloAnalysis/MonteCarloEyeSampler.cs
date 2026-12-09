using System.Collections.Immutable;
using CAP_Core.Analysis.MonteCarloAnalysis;
using CAP_Core.Components.Core;
using CAP_Core.Components.Process;
using CAP_Core.LightCalculation;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.AnalysisOutput;
using CAP.Avalonia.ViewModels.Analysis.EyeDiagram;
using CAP.Avalonia.ViewModels.Canvas;

namespace CAP.Avalonia.ViewModels.Analysis.MonteCarloAnalysis;

/// <summary>Captures the existing Monte Carlo eye metric before scheduling any sample.</summary>
internal sealed class MonteCarloEyeSampler
{
    private readonly MonteCarloEyeMetric _metric;
    private readonly Func<ISystemMatrixBuilder, ISystemMatrixBuilder>? _decorateBuilder;

    public MonteCarloEyeSampler(DesignCanvasViewModel canvas, AnalysisOutputResolution resolution,
        Func<ISystemMatrixBuilder, ISystemMatrixBuilder>? decorateBuilder = null)
    {
        var (circuit, excitation) = TransientCircuitFactory.Capture(canvas);
        var designated = resolution.State == AnalysisOutputState.DesignatedValid
            ? AnalysisOutputResolver.CollectLightPinIds(resolution.Output!) : null;
        _metric = new(circuit, excitation, designated, resolution.State == AnalysisOutputState.MultipleCandidates,
            new(EyeTraceSelector.NoSignalAtDesignatedOutputError, EyeTraceSelector.BelowNoiseFloorError,
                EyeTraceSelector.MultipleOutputsWarning), LocalizationService.Instance.Translate("Analysis.Common.NoLaserOn"))
        {
            Detectors = Services.SimulationService.GetAllComponentsRecursively(canvas.Components)
                .Where(c => c is not ComponentGroup).Distinct()
                .SelectMany(c => c.PhysicalPins
                .Where(p => p.LogicalPin != null)
                .SelectMany(p => new[] { p.LogicalPin.IDInFlow, p.LogicalPin.IDOutFlow }
                    .Select(id => KeyValuePair.Create(id, c.Photodetector
                        ?? CAP_Core.LightCalculation.Photodetection.PhotodetectorResolver.Generic))))
                .ToImmutableDictionary()
        };
        _decorateBuilder = decorateBuilder;
    }

    internal MonteCarloEyeSnapshot Capture(MonteCarloConfiguration configuration,
        IReadOnlyList<Component> participants, ProcessTolerances tolerances) =>
        MonteCarloEyeSnapshot.Capture(configuration, _metric, participants, tolerances);

    /// <summary>Runs one captured metric with a caller-supplied, worker-owned decorator.</summary>
    public Task<double[]> SampleAsync(CancellationToken cancellationToken) =>
        Task.Run(() => new[] { _metric.Solve(cancellationToken, _decorateBuilder) }, cancellationToken);
}
