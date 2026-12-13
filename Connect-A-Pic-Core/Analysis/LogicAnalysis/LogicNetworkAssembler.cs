using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;

namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>
/// Assembles an evaluable <see cref="LogicNetworkEvaluator"/> straight from a loaded
/// design — no hand-built <see cref="LogicGateInstance"/>s: every group carrying a
/// persisted <see cref="TruthTablePinAssignment"/> is a logic gate, its
/// <see cref="LogicGateModel"/> is re-extracted with exactly the persisted pin roles
/// and threshold, and the design's own connections wire the gates (the canvas stays
/// the source of truth, see <see cref="LogicNetworkBuilder"/>). Groups without a
/// persisted assignment are not gates: the assembler descends into them, so a gate
/// nested inside a hierarchical cell instance joins the network like a top-level one
/// — every gate is identified by its group identifier path, never by its name (see
/// <see cref="LogicGateCollector"/>), so pasted or same-named gates stay distinct — and each
/// pin-bound frozen internal path of such a plain group
/// becomes a virtual connection — the intra-cell wiring of a hierarchical design is
/// frozen into the cell, never live on the canvas. A gate group's own internal paths
/// are its extracted behaviour, never network edges. A design with no gate group at
/// all is reported as a readable error instead of yielding an empty network.
/// Identical groups are extracted per instance — the extraction is the source of the
/// model, and caching would only ever save simulation runs, never change the result.
/// </summary>
public class LogicNetworkAssembler : ILogicNetworkAssembler
{
    private readonly TruthTableExtractor _extractor;
    private readonly LogicNetworkBuilder _builder;

    /// <summary>
    /// Creates an assembler over the pipeline stages; the parameterless defaults cover
    /// the production path, tests inject their own stages.
    /// </summary>
    /// <param name="extractor">Re-extracts each gate's truth table from its group.</param>
    /// <param name="builder">Derives and validates the network from gates and connections.</param>
    public LogicNetworkAssembler(TruthTableExtractor? extractor = null, LogicNetworkBuilder? builder = null)
    {
        _extractor = extractor ?? new TruthTableExtractor();
        _builder = builder ?? new LogicNetworkBuilder();
    }

    /// <summary>
    /// Builds the logic network of a loaded design: collects the gate groups (every
    /// group with a persisted <see cref="TruthTablePinAssignment"/>, nested ones
    /// included), re-extracts each gate's model with the persisted roles and
    /// threshold, and lets the <see cref="LogicNetworkBuilder"/> derive the wiring
    /// from <paramref name="connections"/> plus the frozen internal paths of the
    /// plain groups the gates nest in. Extraction and builder errors pass through
    /// unchanged — their messages name the offending pins.
    /// </summary>
    /// <param name="components">
    /// The design's top-level components. Non-group components and groups without a
    /// persisted assignment are no gates themselves, but a plain group's subtree and
    /// frozen internal paths take part.
    /// </param>
    /// <param name="connections">
    /// The design's waveguide connections. Only connections joining external pins of
    /// two gate groups take part in wiring; everything else is ignored.
    /// </param>
    /// <param name="wavelengthNm">Laser wavelength in nm the gate tables are re-extracted at.</param>
    /// <param name="cancellationToken">Cancels the assembly between combinations.</param>
    /// <returns>The validated, evaluation-ready network behind the design's gate groups.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="components"/> or <paramref name="connections"/> is null.
    /// </exception>
    /// <exception cref="InvalidOperationException">The design contains no gate group.</exception>
    public Task<LogicNetworkEvaluator> AssembleAsync(
        IReadOnlyList<Component> components,
        IReadOnlyList<WaveguideConnection> connections,
        int wavelengthNm,
        CancellationToken cancellationToken = default) =>
        AssembleAsync(components, connections, wavelengthNm, NoCaptureYield.Instance, cancellationToken);

    /// <inheritdoc />
    public async Task<LogicNetworkEvaluator> AssembleAsync(
        IReadOnlyList<Component> components,
        IReadOnlyList<WaveguideConnection> connections,
        int wavelengthNm,
        ICaptureYield captureSlices,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(captureSlices);
        cancellationToken.ThrowIfCancellationRequested();
        // Resumes on the owner: only the solve leaves the thread that owns the design.
        var snapshot = await LogicNetworkSnapshot.CaptureAsync(
            components, connections, wavelengthNm, _builder, captureSlices, cancellationToken);
        return await SolveSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Worker boundary for assembling captured physics and network topology.</summary>
    protected virtual Task<LogicNetworkEvaluator> SolveSnapshotAsync(
        LogicNetworkSnapshot snapshot, CancellationToken cancellationToken) =>
        Task.Run(() => snapshot.SolveAsync(_extractor, cancellationToken), cancellationToken);
}
