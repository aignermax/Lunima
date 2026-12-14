using CAP_DataAccess.Updates;
using System.IO;
using System.Net.Http;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Update;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Analysis;
using CAP.Avalonia.ViewModels.Analysis.AnalysisOutput;
using CAP.Avalonia.ViewModels.Analysis.EyeDiagram;
using CAP.Avalonia.ViewModels.Analysis.MonteCarloAnalysis;
using CAP.Avalonia.ViewModels.Analysis.WavelengthSpectrum;
using CAP.Avalonia.ViewModels.Analysis.OnaAnalysis;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Diagnostics;
using CAP.Avalonia.ViewModels.Hierarchy;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Properties;
using CAP.Avalonia.ViewModels.Properties.Editors;
using CAP.Avalonia.ViewModels.Update;
using CAP.Avalonia.ViewModels.AI;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.PdkOffset;
using CAP_Core.Components.Creation;
using CAP_Core.Export;
using CAP_DataAccess.Components.ComponentDraftMapper;
using Moq;

namespace UnitTests.Helpers;

/// <summary>
/// Factory helpers for creating <see cref="MainViewModel"/> instances in tests.
/// Provides minimal but valid dependencies for all sub-ViewModels.
/// </summary>
public static class MainViewModelTestHelper
{
    /// <summary>
    /// Creates a fully wired <see cref="MainViewModel"/> with default test dependencies.
    /// </summary>
    public static MainViewModel CreateMainViewModel(
        SimulationService? simulationService = null,
        CommandManager? commandManager = null,
        UserPreferencesService? preferencesService = null,
        GroupLibraryManager? libraryManager = null,
        DesignCanvasViewModel? canvas = null,
        LeftPanelViewModel? leftPanel = null,
        CAP.Avalonia.Services.BuiltLogicNetworkProvider? logicNetworkProvider = null,
        UpdateViewModel? updateViewModel = null,
        GdsPreviewRenderService? previewService = null,
        CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager.PythonStartupViewModel? pythonStartup = null,
        CAP.Avalonia.ViewModels.Logic.IsaPlayground.IsaPlaygroundViewModel? isaPlayground = null,
        CAP_DataAccess.Persistence.NativeDesign.INativeDesignFileStore? designFiles = null,
        GdsExportViewModel? gdsExportViewModel = null,
        MonteCarloViewModel? monteCarloViewModel = null,
        TimeDomainViewModel? transientViewModel = null,
        EyeDiagramViewModel? eyeViewModel = null,
        CAP.Avalonia.ViewModels.Analysis.LogicAnalysis.TruthTableViewModel? truthTableViewModel = null,
        CAP.Avalonia.ViewModels.Feedback.FeedbackViewModel? feedback = null)
    {
        canvas ??= new DesignCanvasViewModel();
        commandManager ??= new CommandManager();
        // Isolated temp-file prefs so AiAssistant auto-persist and every
        // other *Changed handler cannot clobber the developer's real file.
        preferencesService ??= new UserPreferencesService(
            Path.Combine(Path.GetTempPath(), $"cap-test-prefs-{Guid.NewGuid()}.json"));
        libraryManager ??= new GroupLibraryManager();
        simulationService ??= new SimulationService();

        var pdkLoader = new PdkLoader();
        // Registry browser backed by the committed fixtures — no network access. Shared
        // between LeftPanel (search hint, #772) and MainViewModel (the window itself).
        var registryBrowser = new CAP.Avalonia.ViewModels.ComponentRegistry.RegistryBrowser.RegistryBrowserViewModel(
            new UnitTests.ComponentRegistry.RegistryClient.RegistryTestHarness().CreateClient());
        // A caller-supplied LeftPanel (UI-flow tests) must share canvas/prefs with the rest of the VM.
        leftPanel ??= CreateLeftPanelViewModel(canvas, libraryManager, pdkLoader, preferencesService, commandManager, registryBrowser);
        var rightPanel = CreateRightPanelViewModel(canvas, preferencesService, logicNetworkProvider, truthTableViewModel);
        var bottomPanel = CreateBottomPanelViewModel(canvas, commandManager, monteCarloViewModel, transientViewModel, eyeViewModel);

        var errorConsoleService = new CAP_Core.ErrorConsoleService();
        var gdsExportVm = gdsExportViewModel ?? new GdsExportViewModel(new GdsExportService(), new global::CAP_Core.Export.PythonDiscoveryService(), errorConsoleService);
        var updateVm = updateViewModel ?? new UpdateViewModel(
            new UpdateChecker(new HttpClient(), "aignermax", "Connect-A-PIC-Pro"),
            new UpdateDownloader(new HttpClient()),
            preferencesService,
            Mock.Of<IUrlLauncher>(),
            Mock.Of<IInstaller>());
        var photonTorchVm = new PhotonTorchExportViewModel(Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(), new PhotonTorchExporter(), canvas);
        var verilogAVm = new VerilogAExportViewModel(new VerilogAExporter(), new VerilogAFileWriter(), canvas, Mock.Of<IUrlLauncher>());
        var gdsFactoryVm = new GdsFactoryExportViewModel(Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(), canvas, new GdsExportService(), errorConsole: errorConsoleService);
        // Test-isolated design-scoped GDS components (#830): registers imported
        // sets on the LeftPanel and caches .gds bytes in a unique temp dir so a
        // UI-flow import never touches the developer's real cache or PDKs.
        var capturedLeftPanel = leftPanel;
        var designScope = new CAP.Avalonia.Services.GdsImport.DesignScope.DesignScopedGdsComponentService(
            capturedLeftPanel.RegisterDesignScopedPdk,
            capturedLeftPanel.RemoveDesignScopedPdk,
            Path.Combine(Path.GetTempPath(), $"cap-test-gds-cache-{Guid.NewGuid()}"));
        var gdsSource = new CAP_DataAccess.Import.Gds.GdsSourceReader();
        var gdsImportButton = new CAP.Avalonia.ViewModels.GdsImport.GdsImportButtonViewModel(
            new CAP.Avalonia.Services.GdsImport.GdsImportService(
                gdsSource, designScope,
                () => capturedLeftPanel.AllTemplates.ToList()),
            new CAP.Avalonia.Services.GdsImport.GdsPlacementExecutor(
                canvas, commandManager, () => capturedLeftPanel.AllTemplates.ToList()),
            errorConsoleService);

        var examples = new ExampleDesignsService(new FileExampleCatalog());
        var recentProjects = new RecentProjectsService(preferencesService);
        isaPlayground ??= new CAP.Avalonia.ViewModels.Logic.IsaPlayground.IsaPlaygroundViewModel(examples);
        var home = new CAP.Avalonia.ViewModels.Home.HomeViewModel(recentProjects, preferencesService, examples);

        return new MainViewModel(
            Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(),
            home,
            CAP.Avalonia.ViewModels.Onboarding.LearningJourneys.LearningJourneyChapters.Create(
                canvas, rightPanel, bottomPanel, commandManager, isaPlayground),
            designFiles ?? new CAP_DataAccess.Persistence.NativeDesign.NativeDesignFileStore(),
            canvas,
            simulationService,
            new SimpleNazcaExporter(),
            new CAP_Core.Export.SaxExporter(),
            commandManager,
            preferencesService,
            preferencesService,
            new GroupPreviewGenerator(),
            Mock.Of<IInputDialogService>(),
            errorConsoleService,
            gdsExportVm,
            updateVm,
            leftPanel,
            rightPanel,
            bottomPanel,
            new ViewportControlViewModel(canvas),
            new PdkOffsetEditorViewModel(new CAP_DataAccess.Components.ComponentDraftMapper.BundledPdkCatalog(AppContext.BaseDirectory), pdkLoader, new PdkJsonSaver(), new PdkManagerViewModel()),
            photonTorchVm,
            verilogAVm,
            gdsFactoryVm,
            new CAP.Avalonia.ViewModels.Canvas.ChipSizeViewModel(preferencesService, canvas),
            // Test-isolated user S-matrix store: a unique temp path per call so
            // tests don't contaminate each other or the developer's real file.
            new CAP.Avalonia.Services.UserSMatrixOverrideStore(
                Path.Combine(Path.GetTempPath(), $"sparam-overrides-test-{Guid.NewGuid()}.json")),
            previewService ?? new GdsPreviewRenderService(new NazcaComponentPreviewService("python3", "/nonexistent/script.py"), new GdsPreviewDiskCache()),
            registryBrowser,
            gdsImportButton,
            designScopedGdsComponents: designScope,
            pythonStartup: pythonStartup,
            feedback: feedback,
            hierarchyExpansion: new CAP.Avalonia.Services.GdsImport.GdsHierarchyExpansionService(gdsSource, designScope),
            recentProjectsService: recentProjects);
    }

    /// <summary>
    /// Creates a <see cref="LeftPanelViewModel"/> with all required sub-VM dependencies.
    /// </summary>
    public static LeftPanelViewModel CreateLeftPanelViewModel(
        DesignCanvasViewModel? canvas = null,
        GroupLibraryManager? libraryManager = null,
        PdkLoader? pdkLoader = null,
        UserPreferencesService? preferencesService = null,
        CommandManager? commandManager = null,
        CAP.Avalonia.ViewModels.ComponentRegistry.RegistryBrowser.RegistryBrowserViewModel? registryBrowser = null)
    {
        canvas ??= new DesignCanvasViewModel();
        libraryManager ??= new GroupLibraryManager();
        pdkLoader ??= new PdkLoader();
        // Isolated temp-file prefs — the real file must never be touched by tests.
        preferencesService ??= new UserPreferencesService(
            Path.Combine(Path.GetTempPath(), $"cap-test-prefs-{Guid.NewGuid()}.json"));

        var isolatedUserPdkRoot = Path.Combine(Path.GetTempPath(), $"cap-test-userpdks-{Guid.NewGuid()}");
        var leftPanel = new LeftPanelViewModel(new CAP_DataAccess.Components.ComponentDraftMapper.BundledPdkCatalog(AppContext.BaseDirectory),
            canvas,
            libraryManager,
            pdkLoader,
            preferencesService, preferencesService,
            new HierarchyPanelViewModel(canvas),
            new PdkManagerViewModel(),
            new ComponentLibraryViewModel(libraryManager),
            registryBrowser: registryBrowser,
            userPdkLibrary: new CAP_DataAccess.Components.AddCustomComponent.UserPdkStore(
                isolatedUserPdkRoot, new CAP_DataAccess.Components.ComponentDraftMapper.PdkJsonSaver(), pdkLoader));

        // Isolate from the developer's real user-PDK folder: the startup reload must scan an
        // empty temp dir, otherwise template counts/status texts become machine-dependent
        // (UiFlowTestHost already isolates this way; CI is green only because its folder is empty).

        Directory.CreateDirectory(isolatedUserPdkRoot);
        leftPanel.UserPdkStartupRootOverride = isolatedUserPdkRoot;

        return leftPanel;
    }

    /// <summary>
    /// Creates a <see cref="RightPanelViewModel"/> with all required sub-VM dependencies.
    /// </summary>
    public static RightPanelViewModel CreateRightPanelViewModel(
        DesignCanvasViewModel? canvas = null,
        UserPreferencesService? preferencesService = null,
        CAP.Avalonia.Services.BuiltLogicNetworkProvider? logicNetworkProvider = null,
        CAP.Avalonia.ViewModels.Analysis.LogicAnalysis.TruthTableViewModel? truthTableViewModel = null)
    {
        canvas ??= new DesignCanvasViewModel();
        preferencesService ??= new UserPreferencesService(
            Path.Combine(Path.GetTempPath(), $"cap-test-prefs-{Guid.NewGuid()}.json"));

        return new RightPanelViewModel(
            canvas,
            preferencesService,
            new ParameterSweepViewModel(),
            new RoutingDiagnosticsViewModel(),
            new DesignValidationViewModel(),
            new ComponentDimensionDiagnosticsViewModel(canvas),
            new ComponentDimensionViewModel(),
            new ExportValidationViewModel(),
            new SMatrixPerformanceViewModel(),
            new CompressLayoutViewModel(),
            new GroupSMatrixViewModel(),
            new ArchitectureReportViewModel(),
            new PdkConsistencyViewModel(new CAP_DataAccess.Components.ComponentDraftMapper.PdkLoader()),
            new AiAssistantViewModel(Moq.Mock.Of<CAP.Avalonia.Services.IUrlLauncher>(), Mock.Of<IAiService>(), preferencesService),
            new OnaSweepViewModel(),
            new CAP.Avalonia.ViewModels.Export.Netlist.NetlistViewModel(),
            truthTableViewModel ?? new CAP.Avalonia.ViewModels.Analysis.LogicAnalysis.TruthTableViewModel(),
            new CAP.Avalonia.ViewModels.Analysis.LogicAnalysis.LogicPanelViewModel(
                builtNetworkProvider: logicNetworkProvider),
            // Production provider order (CanvasAndPanelExtensions): most specific
            // first, generic fallback last — so panel tests see real editors.
            new ComponentEditorFactory(new IComponentEditorProvider[]
            {
                new OnaAnalyzerEditorProvider(),
                new LightSourceEditorProvider(),
                new ParametricParametersEditorProvider(),
                new SliderEditorProvider(),
                new GenericComponentEditorProvider()
            }));
    }

    /// <summary>
    /// Creates a <see cref="BottomPanelViewModel"/> with all required sub-VM dependencies.
    /// </summary>
    public static BottomPanelViewModel CreateBottomPanelViewModel(
        DesignCanvasViewModel? canvas = null,
        CommandManager? commandManager = null,
        MonteCarloViewModel? monteCarloViewModel = null,
        TimeDomainViewModel? transientViewModel = null,
        EyeDiagramViewModel? eyeViewModel = null)
    {
        canvas ??= new DesignCanvasViewModel();
        commandManager ??= new CommandManager();
        var errorConsoleService = new CAP_Core.ErrorConsoleService();

        return new BottomPanelViewModel(
            canvas,
            commandManager,
            new ConnectionRoutingViewModel(canvas, commandManager),
            new CAP.Avalonia.ViewModels.Canvas.RerouteImported.RerouteImportedRoutesViewModel(canvas, commandManager),
            new LengthMatchingViewModel(canvas),
            new ElementLockViewModel(),
            new ErrorConsoleViewModel(errorConsoleService),
            new AnalysisDockViewModel(
                transientViewModel ?? new TimeDomainViewModel(),
                eyeViewModel ?? new EyeDiagramViewModel(),
                new WavelengthSpectrumViewModel(new CAP_Core.Analysis.MeasuredSpectrum.MeasuredSpectrumFileSource()),
                new AnalysisOutputPanelViewModel(),
                monteCarloViewModel ?? new MonteCarloViewModel(),
                new CAP.Avalonia.ViewModels.Analysis.CircuitOptimization.CircuitOptimizationViewModel(new CommandManager())));
    }
}
