using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Notifications;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Export.OpenEbl;
using CAP.Avalonia.ViewModels.Logic.IsaPlayground;
using CAP.Avalonia.ViewModels.Onboarding.FirstStepsTutorial;
using CAP.Avalonia.ViewModels.PdkResolution;
using CAP.Avalonia.ViewModels.Properties.Editors;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Solvers;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell;
using CAP_Core;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Persistence.PIR;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>Resolves window feature factories at the composition root, before the view is shown.</summary>
public static class MainWindowComposition
{
    /// <summary>The desktop window around the editor shell.</summary>
    public static MainWindow Create(IServiceProvider services, MainViewModel model, Func<Task>? retire = null) =>
        new(CreateShell(services, model)) { DataContext = model, RetireApplicationAsync = retire };

    /// <summary>The editor shell with its window factories resolved; the browser host shows it directly.</summary>
    public static MainShellView CreateShell(IServiceProvider services, MainViewModel model)
    {
        var editors = new ComponentEditorHostFactory((owner, _) => new ComponentSettingsDialogFactory(
            services.GetRequiredService<CAP_DataAccess.Import.ISParameterImportCatalog>(), owner,
            services.GetService<ErrorConsoleService>(), services.GetService<IPortMappingDialogService>(),
            services.GetService<IFdtdSMatrixService>(), services.GetService<NazcaComponentPreviewService>(),
            services.GetService<GdsFactoryComponentPreviewService>(), services.GetService<IDockerSetupDialogService>(),
            services.GetService<INotificationService>(), services.GetService<FdtdBackendRegistry>(), services.GetService<IUrlLauncher>(),
            services.GetService<Services.Lifetime.ApplicationWorkCoordinator>(),
            services.GetService<CAP_Core.Solvers.Fdtd.FieldView.FdtdFieldStore>(),
            services.GetService<CAP_Core.Solvers.Fdtd.RunPlanning.FdtdMemoryBudget>(),
            services.GetRequiredService<CAP_DataAccess.Import.ISMatrixFileWriter>()),
            services.GetService<IUserPdkLibrary>(), services.GetService<ITemplateSMatrixStore>(),
            services.GetService<ProcessEditorFactory>());
        var tools = new ShellToolWindowFactory(
            () => services.GetRequiredService<SettingsWindowViewModel>(),
            owner => ModeSolverWindowComposition.ShowAsync(services, owner), () => services.GetService<IsaPlaygroundViewModel>(),
            () => services.GetService<RunProgramTourViewModel>(), () => services.GetService<PdkResolutionCheckViewModel>(),
            () => services.GetService<OpenEblCheckViewModel>(),
            () => services.GetRequiredService<ViewModels.Analysis.OnaAnalysis.OnaSweepViewModel>());
        var panels = new ShellPanelDialogBindings(services.GetService<IPdkImportWorkflow>(),
            services.GetService<OnaAnalyzerEditorProvider>(), services.GetService<NotificationService>());
        return new MainShellView(editors, tools, panels, ResolveHostContext(services)) { DataContext = model };
    }

    /// <summary>The app's host services; desktop defaults for containers without them (UI tests).</summary>
    private static Views.Shell.Hosting.ShellHostContext ResolveHostContext(IServiceProvider services)
    {
        if (services.GetService<Views.Shell.Hosting.ShellDialogHost>() is not { } dialogs)
            return DefaultMainWindowComposition.CreateHostContext();
        return new Views.Shell.Hosting.ShellHostContext(dialogs, services.GetRequiredService<IUrlLauncher>(),
            services.GetRequiredService<IInputDialogService>(), services.GetService<IFileDialogService>());
    }
}
