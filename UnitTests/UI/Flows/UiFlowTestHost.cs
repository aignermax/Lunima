using Avalonia.Threading;
using CAP.Avalonia;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Hierarchy;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.Views;
using CAP_Core;
using CAP_Core.Components.Creation;
using CAP_Core.Components.Process;
using CAP_Core.Export;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using UnitTests.Helpers;

namespace UnitTests.UI.Flows;

/// <summary>
/// Boots the REAL <see cref="MainWindow"/> (code-behind wireups included) headless for
/// click-through user-story tests: real views, real bindings, simulated mouse/keyboard.
/// Only the outermost seams are faked — geometry rendering (no Python in tests), the
/// user-pdks root (temp dir instead of the developer's real folder), preferences (temp file),
/// and window composition (a minimal provider carrying just the temp <see cref="UserPdkStore"/>).
/// </summary>
internal sealed class UiFlowTestHost : IDisposable
{
    public MainWindow Window { get; }

    public MainViewModel Vm { get; }

    /// <summary>Store rooted in <see cref="UserPdkRoot"/> — where forks and new PDKs land.</summary>
    public UserPdkStore UserPdkStore { get; }

    public string UserPdkRoot { get; }

    private readonly string _prefsPath;
    private readonly IServiceProvider? _previousServices;
    private readonly string _previousLanguageCode;

    public UiFlowTestHost(CAP.Avalonia.Controls.Canvas.ComponentPreview.GdsPreviewRenderService? previewService = null,
        CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager.PythonStartupViewModel? pythonStartup = null,
        UserPreferencesService? preferences = null,
        Func<Task>? retireApplicationAsync = null,
        CAP_Core.Solvers.Fdtd.IFdtdSMatrixService? fdtd = null,
        CAP.Avalonia.Services.Solvers.FdtdBackendRegistry? fdtdRegistry = null,
        IPdkGeometryRenderer? geometryRenderer = null,
        Action<IServiceCollection>? configureServices = null)
    {
        // Flow tests look up buttons/tooltips by their English literals; the process-global
        // localization singleton follows the OS display language, so pin English for the
        // test (restored in Dispose) to keep the suite green on non-English machines.
        _previousLanguageCode = CAP.Avalonia.Services.Localization.LocalizationService.Instance.ActiveLanguageCode;
        CAP.Avalonia.Services.Localization.LocalizationService.Instance.SetLanguage("en");

        var id = Guid.NewGuid().ToString("N");
        UserPdkRoot = Path.Combine(Path.GetTempPath(), $"lunima-uiflow-pdks-{id}");
        _prefsPath = Path.Combine(Path.GetTempPath(), $"lunima-uiflow-prefs-{id}.json");

        var prefs = preferences ?? new UserPreferencesService(_prefsPath);
        var canvas = new DesignCanvasViewModel();
        var commandManager = new CommandManager();
        var libraryManager = new GroupLibraryManager();
        UserPdkStore = new UserPdkStore(UserPdkRoot, new PdkJsonSaver(), new PdkLoader());

        var leftPanel = new LeftPanelViewModel(new CAP_DataAccess.Components.ComponentDraftMapper.BundledPdkCatalog(AppContext.BaseDirectory),
            canvas, libraryManager, new PdkLoader(), prefs, prefs,
            new HierarchyPanelViewModel(canvas), new PdkManagerViewModel(),
            new ComponentLibraryViewModel(libraryManager),
            errorConsole: new ErrorConsoleService(),
            addCustomComponentDeps: new AddCustomComponentDependencies(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
                new ComponentGeometryExtractor(geometryRenderer ?? StubRenderer(), geometryRenderer ?? StubRenderer()),
                Fdtd: fdtd, UserPdkStore, BackendRegistry: fdtdRegistry))
        {
            UserPdkStartupRootOverride = UserPdkRoot,
        };

        Vm = MainViewModelTestHelper.CreateMainViewModel(
            commandManager: commandManager,
            preferencesService: prefs,
            libraryManager: libraryManager,
            canvas: canvas,
            leftPanel: leftPanel,
            previewService: previewService, pythonStartup: pythonStartup);

        // The startup process picker (issue #570) would otherwise open modally over the window
        // right after Loaded; a pre-established Playground process makes it a no-op.
        Vm.FileOperations.SetActiveProcess(ActiveProcessSelection.Playground(), markDirty: false);

        // Compose optional window features from an isolated provider; these flows need
        // the UserPdkStore, while other optional dialogs remain unavailable.
        var services = new ServiceCollection();
        services.AddSingleton(UserPdkStore);
        services.AddSingleton<IUserPdkLibrary>(UserPdkStore);
        services.AddSingleton<CAP_DataAccess.Import.ISParameterImportCatalog>(
            global::UnitTests.Helpers.SParameterImportTestCatalog.Create());
        services.AddSingleton(new CAP.Avalonia.Views.Shell.ProcessEditorFactory(
            new BundledPdkCatalog(AppContext.BaseDirectory),
            new IProcessImporter[] { new UpdkYamlProcessImporter(), new NazcaCsvProcessImporter() },
            new PdkJsonSaver(), UserPdkStore));
        configureServices?.Invoke(services);
        _previousServices = App.Services;
        App.OverrideServicesForTesting(services.BuildServiceProvider());

        Window = CAP.Avalonia.DI.MainWindowComposition.Create(App.Services, Vm, retireApplicationAsync);
        // Hover tooltips use overlay popup hosts in headless mode and can consume the
        // next synthetic click after a panel changes. Action flows keep tooltip text
        // available for lookup; dedicated tooltip tests use their own fixture.
        global::Avalonia.Controls.ToolTip.SetServiceEnabled(Window, false);
        Window.Show();
        Dispatcher.UIThread.RunJobs();

        // The Home overlay (#694) covers the canvas at startup and would swallow the
        // flow tests' clicks — dismiss it the same way an opened project does.
        Vm.Home.OnProjectOpened();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The library ListBox bound to <c>LeftPanel.FilteredTemplates</c>.</summary>
    public global::Avalonia.Controls.ListBox LibraryListBox =>
        UiInput.Descendants<global::Avalonia.Controls.ListBox>(Window)
            .First(l => ReferenceEquals(l.ItemsSource, Vm.LeftPanel.FilteredTemplates));

    /// <summary>
    /// Geometry renderer stub: every render succeeds with a small 2-pin cell, so "Save changes"
    /// (which re-renders the edited code) works without a Python environment.
    /// </summary>
    private static IPdkGeometryRenderer StubRenderer()
    {
        var ok = new NazcaPreviewResult
        {
            Success = true,
            XMin = 0,
            YMin = 0,
            XMax = 8,
            YMax = 1.5,
            Polygons = new List<NazcaPreviewPolygon> { new() { Layer = 1, Vertices = new List<(double, double)>() { (0, 0), (8, 0), (8, 1.5), (0, 1.5) } } },
            Pins = new List<NazcaPreviewPin>
            {
                new() { Name = "o1", X = 0, Y = 0.75, Angle = 180 },
                new() { Name = "o2", X = 8, Y = 0.75, Angle = 0 },
            },
        };
        var mock = new Mock<IPdkGeometryRenderer>();
        mock.Setup(r => r.RenderAsync(It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ok);
        mock.Setup(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ok);
        return mock.Object;
    }

    public void Dispose()
    {
        foreach (var owned in Window.OwnedWindows.ToList())
            owned.Close();
        // This temporary fixture is being discarded, not asking the user to save.
        // The real headless save-prompt service returns Cancel, which would leave
        // this window alive and leak focus/input state into the shared UI session.
        Vm.FileOperations.HasUnsavedChanges = false;
        Window.Close();
        Dispatcher.UIThread.RunJobs();

        // App.Services is process-global static state — restore it so later suites in the same
        // test process never resolve this host's (deleted) temp store.
        App.OverrideServicesForTesting(_previousServices!);
        CAP.Avalonia.Services.Localization.LocalizationService.Instance.SetLanguage(_previousLanguageCode);

        try { File.Delete(_prefsPath); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (Directory.Exists(UserPdkRoot))
        {
            try { Directory.Delete(UserPdkRoot, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
