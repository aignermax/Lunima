using CAP.Avalonia.Services.Solvers;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Components.AddCustomComponent;

namespace CAP.Avalonia.Services.AddCustomComponent;

/// <summary>
/// Bundles the "add custom component → user PDK" feature's optional collaborators so
/// <c>LeftPanelViewModel</c> takes one constructor parameter instead of several.
/// </summary>
public sealed record AddCustomComponentDependencies(
    CAP_DataAccess.Import.ISParameterImportCatalog SParameterImports,
    ComponentGeometryExtractor Extractor, IFdtdSMatrixService? Fdtd, IUserPdkLibrary UserPdkStore,
    ErrorConsoleService? ErrorConsole = null,
    FdtdBackendRegistry? BackendRegistry = null, IUrlLauncher? UrlLauncher = null,
    Lifetime.ApplicationWorkCoordinator? ApplicationWork = null,
    CAP_Core.Solvers.Fdtd.RunPlanning.FdtdMemoryBudget? MemoryBudget = null);
