using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>Connects a definition draft to the shared run surface without modifying a placed instance.</summary>
public sealed record FdtdDefinitionTarget(
    Func<CancellationToken, Task<FdtdSMatrixRequest?>> BuildRequest,
    Func<FdtdRunFootprint?> GetFootprint,
    Action<ComponentSMatrixData> StoreResult,
    Func<bool> CanRun);
