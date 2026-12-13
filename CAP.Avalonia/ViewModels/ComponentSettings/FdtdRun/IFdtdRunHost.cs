using CAP_Core.Documents;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// What an FDTD run needs from the window hosting it: the geometry to simulate and a place
/// to store the result. The instance settings dialog and the definition editor each supply one.
/// </summary>
public interface IFdtdRunHost
{
    /// <summary>Name of the simulated component, used in status texts, toasts and error-console entries.</summary>
    string DisplayName { get; }

    /// <summary>Key under which the run's light field is stored per user; empty when it is not stored.</summary>
    string FieldScopeKey { get; }

    /// <summary>Document whose identity a run must still match to publish its result; null when not document-bound.</summary>
    DocumentSession? Document { get; }

    /// <summary>Identity of <see cref="Document"/> captured when the host was configured.</summary>
    DocumentIdentity? DocumentIdentity { get; }

    /// <summary>True while the host's target still exists and belongs to the current document.</summary>
    bool IsCurrent { get; }

    /// <summary>True when the host has a geometry source a run can be computed from.</summary>
    bool HasRunTarget { get; }

    /// <summary>True while host-side work (an import, a preview, a save) must not overlap a run.</summary>
    bool IsHostBusy { get; }

    /// <summary>Size and port count of the geometry, for the pre-run estimate; null when unknown.</summary>
    FdtdRunFootprint? GetFootprint();

    /// <summary>
    /// Renders the geometry into a solver request. Throws <see cref="InvalidOperationException"/>
    /// with an actionable message when the geometry cannot be exported.
    /// </summary>
    Task<FdtdSMatrixRequest?> BuildRequestAsync(CancellationToken ct);

    /// <summary>Stores a finished run's S-matrix and says what to report about it.</summary>
    FdtdRunCommit StoreResult(FdtdSMatrixResult result, ComponentSMatrixData data, string note);
}

/// <summary>What the run surface reports after a host stored a result.</summary>
/// <param name="SolverStatus">Status line shown under the run controls.</param>
/// <param name="SuccessNotice">Optional toast for the main window; null shows none.</param>
public sealed record FdtdRunCommit(string SolverStatus, string? SuccessNotice = null);
