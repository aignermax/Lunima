using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;

/// <summary>Completed link analysis: a report, or the reason none could be produced.</summary>
/// <param name="Report">The link report; null when <paramref name="Error"/> is set.</param>
/// <param name="Error">Why the analysis could not run.</param>
public sealed record LinkAnalysisOutcome(LinkAnalysisReport? Report, string? Error);

/// <summary>
/// Runs the link analysis for a design canvas — shared by the Link tab and the
/// <c>link_analysis</c> agent tool so both report the same numbers. Editor state is captured
/// under the caller's commit permission; the CW simulation and the analytic link evaluation
/// run off the UI thread.
/// </summary>
public sealed class LinkAnalysisRunner
{
    private readonly SimulationService _simulation;

    /// <summary>Creates a runner on the application's simulation service.</summary>
    public LinkAnalysisRunner(SimulationService simulation) =>
        _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));

    /// <summary>Analyzes the link of <paramref name="canvas"/>.</summary>
    /// <param name="canvas">Design to analyze.</param>
    /// <param name="assumptions">Bit rate, target BER, margin and energy assumptions.</param>
    /// <param name="eye">Optional transient eye result to combine.</param>
    /// <param name="permission">Commit permission of the calling operation; null captures directly.</param>
    /// <param name="token">Cancellation of the caller.</param>
    public async Task<LinkAnalysisOutcome> RunAsync(DesignCanvasViewModel canvas, LinkAssumptions assumptions,
        MeasuredEye? eye, CAP_Contracts.ICommitPermission? permission, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(assumptions);
        assumptions.Validate();
        if (canvas.Components.Count == 0) return Failed("No components placed.");
        LinkAnalysisCapture? capture = null;
        try
        {
            void Capture() => capture = LinkAnalysisCapture.Capture(canvas, _simulation);
            if (permission == null) Capture(); else permission.Commit(Capture);
        }
        catch (InvalidDataException error) { return Failed(error.Message); }
        if (capture!.Lasers.Count == 0) return Failed("No enabled light source found; switch a laser on.");
        var simulation = await _simulation.RunAsync(canvas, token, permission, includeSourceNoise: true);
        token.ThrowIfCancellationRequested();
        if (!simulation.Success || simulation.AbsoluteFieldsSqrtMw == null)
            return Failed(simulation.ErrorMessage ?? "Absolute received power is unavailable.");
        var receivers = capture.Receivers.Select(receiver => Receiver(receiver, simulation)).ToArray();
        var report = await Task.Run(() => Analyze(capture, receivers, assumptions, eye, token), token);
        return new LinkAnalysisOutcome(report, null);
    }

    private static LinkReceiverInput Receiver(NoiseBudgetReceivers receiver, SimulationResult simulation)
    {
        var watts = receiver.PinIds.Sum(id => AbsoluteFieldScaling.PowerAt(simulation.AbsoluteFieldsSqrtMw!, id).Watts);
        return new LinkReceiverInput(receiver.ComponentId, receiver.Detector, watts,
            receiver.EffectiveRinDbPerHz(simulation, watts));
    }

    private static LinkAnalysisReport Analyze(LinkAnalysisCapture capture, LinkReceiverInput[] receivers,
        LinkAssumptions assumptions, MeasuredEye? eye, CancellationToken token)
    {
        var budget = PowerBudgetAnalyzer.Analyze(capture.BudgetInput, assumptions.RequiredMarginDb,
            cancellationToken: token);
        return LinkAnalyzer.Analyze(new LinkAnalysisInput(capture.Lasers, receivers, budget, assumptions, eye), token);
    }

    private static LinkAnalysisOutcome Failed(string message) => new(null, message);
}
