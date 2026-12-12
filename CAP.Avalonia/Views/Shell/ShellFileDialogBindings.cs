using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.GdsImport;
using CAP.Avalonia.ViewModels.Panels;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// Installs the host's file picker into the shell's panels and restores only unchanged slots. The
/// desktop passes a window-owned picker; the web app passes its in-memory file bridge.
/// </summary>
internal sealed class ShellFileDialogBindings : IDisposable
{
    private readonly CallbackBindings _bindings = new();

    public ShellFileDialogBindings(IFileDialogService dialogs, FileOperationsViewModel files, GdsFactoryExportViewModel gdsFactory,
        LeftPanelViewModel library, GdsImportButtonViewModel import, RightPanelViewModel right, BottomPanelViewModel bottom)
    {
        _bindings.BindReference(() => files.FileDialogService, value => files.FileDialogService = value, dialogs);
        _bindings.BindReference(() => files.PhotonTorchExport.FileDialogService, value => files.PhotonTorchExport.FileDialogService = value, dialogs);
        _bindings.BindReference(() => files.VerilogAExport.FileDialogService, value => files.VerilogAExport.FileDialogService = value, dialogs);
        _bindings.BindReference(() => gdsFactory.FileDialogService, value => gdsFactory.FileDialogService = value, dialogs);
        _bindings.BindReference(() => library.FileDialogService, value => library.FileDialogService = value, dialogs);
        _bindings.BindReference(() => import.FileDialogService, value => import.FileDialogService = value, dialogs);
        _bindings.BindReference(() => right.Sweep.FileDialogService, value => right.Sweep.FileDialogService = value, dialogs);
        _bindings.BindReference(() => right.OnaAnalysis.FileDialogService, value => right.OnaAnalysis.FileDialogService = value, dialogs);
        _bindings.BindReference(() => right.RoutingDiagnostics.FileDialogService, value => right.RoutingDiagnostics.FileDialogService = value, dialogs);
        _bindings.BindReference(() => right.Netlist.FileDialogService, value => right.Netlist.FileDialogService = value, dialogs);
        _bindings.BindReference(() => bottom.Analysis.Transient.FileDialogService, value => bottom.Analysis.Transient.FileDialogService = value, dialogs);
        _bindings.BindReference(() => bottom.Analysis.FabCheck.FileDialogService, value => bottom.Analysis.FabCheck.FileDialogService = value, dialogs);
        _bindings.BindReference(() => bottom.Analysis.Eye.FileDialogService, value => bottom.Analysis.Eye.FileDialogService = value, dialogs);
        _bindings.BindReference(() => bottom.Analysis.Spectrum.Overlay.FileDialogService, value => bottom.Analysis.Spectrum.Overlay.FileDialogService = value, dialogs);
    }

    public void Dispose() => _bindings.Dispose();
}
