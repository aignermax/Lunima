namespace CAP_Core.Solvers.Fdtd.Setup;

/// <summary>Builds solver setup without stepping or submitting a cloud job.</summary>
public interface IFdtdSetupService
{
    /// <summary>Returns setup geometry or an actionable failure; no S-matrix is computed.</summary>
    Task<FdtdSMatrixResult> PreviewSetupAsync(FdtdSMatrixRequest request, CancellationToken ct = default);
}
