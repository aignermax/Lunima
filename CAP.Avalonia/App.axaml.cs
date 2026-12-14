using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CAP.Avalonia.DI;
using CAP.Avalonia.Services.DialogSizing;
using CAP.Avalonia.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    private Services.Lifetime.ApplicationLifetimeCoordinator? _lifetime;

    /// <summary>Single-view hosts await this before unloading the application; desktop close uses the same owner.</summary>
    public Task RetireAsync() => _lifetime?.StopAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Test seam (InternalsVisibleTo UnitTests): headless UI-flow tests run without
    /// <see cref="OnFrameworkInitializationCompleted"/>, so they install their own provider here —
    /// Test composition resolves window factories through <see cref="Services"/>.
    /// </summary>
    internal static void OverrideServicesForTesting(IServiceProvider services) => Services = services;

    /// <summary>
    /// Set by the headless agent host before Avalonia setup: that host builds its own container
    /// (<see cref="Services.AgentBridge.Headless.HeadlessAgentSession"/>), so the framework
    /// callback must neither build a second one, start the HTTP bridge nor open a window.
    /// </summary>
    internal static bool HostsHeadlessAgent { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Host-specific registrations applied after <see cref="ConfigureServices"/>, so they replace
    /// shared ones: the web app swaps in its link, file and download services.
    /// </summary>
    public static Action<IServiceCollection>? ConfigureHostServices { get; set; }

    /// <summary>
    /// Host-specific setup of the main view model before the shell shows it: the web app passes a
    /// design from a share link and its own address for new links.
    /// </summary>
    public static Action<MainViewModel>? ConfigureHostMainViewModel { get; set; }

    /// <summary>
    /// Set by the desktop executable: links and files that later starts (or the system) hand to the
    /// running app open in this window. Off for headless and test hosts.
    /// </summary>
    public static bool AcceptDesktopLaunches { get; set; }

    /// <summary>
    /// Set by release builds of the desktop executable: at start, a copy that finds no app for
    /// <c>lunima://</c> links and <c>.lun</c> files registers itself (never over another copy).
    /// </summary>
    public static bool RegisterLinkHandlerAtStart { get; set; }

    private const int LaunchHostStopTimeoutMs = 1000;

    /// <summary>
    /// Registers every feature's services into <paramref name="services"/>.
    /// Extracted from <see cref="OnFrameworkInitializationCompleted"/> so the full DI
    /// graph can be built and validated in a headless test (catches a missing/misplaced
    /// registration that would otherwise only surface as a crash on app start).
    /// </summary>
    public static void ConfigureServices(IServiceCollection services)
    {
        services.AddUpdateFeature();
        services.AddAiAssistantFeature();
        services.AddAgentBridgeFeature();
        services.AddExportFeature();
        services.AddPythonEnvFeature();
        services.AddCoreServices();
        services.AddFeedbackFeature();
        services.AddCanvasAndPanels();
        services.AddCrossingInsertionFeature();
        services.AddSettingsFeature();
        services.AddDesktopIntegrationFeature();
        services.AddPdkOffsetFeature();
        services.AddPdkResolutionFeature();
        services.AddFdtdFeature();
        services.AddModeSolverFeature();
        services.AddNotificationFeature();
        services.AddHomeFeature();
        services.AddOnboardingFeature();
        services.AddComponentRegistryFeature();
        services.AddAddCustomComponentFeature();
        services.AddGdsImportFeature();
        services.AddIsaPlaygroundFeature();
        services.AddLocalizationFeature();

        services.AddSingleton<MainViewModel>();
    }

    /// <summary>
    /// Eagerly resolves DI singletons whose only job is a side effect wired up by their
    /// constructor, with no other code path holding a reference to them — so nothing else
    /// in the graph guarantees they get built. Extracted from
    /// <see cref="OnFrameworkInitializationCompleted"/> so a headless test can assert the
    /// guarantee without needing the full Avalonia application lifecycle.
    /// </summary>
    public static void ActivateStartupSingletons(IServiceProvider services)
    {
        // Restores the persisted Settings → Routing → Crossings toggle and wires the
        // crossing-insertion service into the canvas — must happen before the first
        // routing pass, independent of whether any ViewModel happens to reference it.
        services.GetRequiredService<ViewModels.Canvas.CrossingInsertion.CrossingInsertionCanvasBinder>();

        // Starts the local MCP agent bridge when the user enabled it in Settings (opt-in;
        // a disabled bridge opens no socket).
        services.GetRequiredService<Services.AgentBridge.Hosting.AgentBridgeHost>().ApplySettings();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (HostsHeadlessAgent)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        // Issue #697: re-enforce requested dialog sizes after open (Linux/X11 collapse).
        DialogSizeGuard.Initialize();

        var services = new ServiceCollection();
        ConfigureServices(services);
        ConfigureHostServices?.Invoke(services);
        var provider = services.BuildServiceProvider();
        Services = provider;
        ActivateStartupSingletons(Services);

        // Error-console entries are bound to the UI, but simulations/renders log from
        // worker threads — marshal every append through the UI dispatcher.
        Services.GetRequiredService<CAP_Core.ErrorConsoleService>().PostToUiThread =
            action => global::Avalonia.Threading.Dispatcher.UIThread.Post(action);

        // Apply the persisted UI language (or auto-detect the OS display language when
        // set to "system") before any window binds its localized strings (issue #744).
        Services.GetRequiredService<Services.Localization.LocalizationService>()
            .SetLanguage(Services.GetRequiredService<Services.UserPreferencesService>().GetUiLanguage());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainVm = Services.GetRequiredService<MainViewModel>();
            _lifetime = new Services.Lifetime.ApplicationLifetimeCoordinator(mainVm,
                Services.GetRequiredService<Services.AgentBridge.Hosting.AgentBridgeHost>().RetireAsync,
                provider.DisposeAsync, Services.GetRequiredService<Services.Lifetime.ApplicationWorkCoordinator>());
            // A .lun file, lunima:// link or share link passed on the command line (or by the OS)
            // is opened by the editor shell's Loaded handler (MainShellView).
            mainVm.Launches.SetStartupRequest(CAP.Avalonia.Services.DesktopHandoff.LaunchRequestParser
                .Parse(desktop.Args ?? Array.Empty<string>(), Environment.CurrentDirectory));
            var window = MainWindowComposition.Create(Services, mainVm, RetireAsync);
            desktop.MainWindow = window;
            if (AcceptDesktopLaunches)
            {
                var launches = global::CAP.Avalonia.Services.DesktopIntegration.Hosting.DesktopLaunchHost.Attach(mainVm, () => desktop.MainWindow);
                desktop.Exit += (_, _) => launches.Stop(TimeSpan.FromMilliseconds(LaunchHostStopTimeoutMs));
            }
            if (RegisterLinkHandlerAtStart)
                global::CAP.Avalonia.Services.DesktopIntegration.Hosting.DesktopLaunchHost.RegisterInBackground(
                    Services.GetRequiredService<global::CAP.Avalonia.Services.DesktopIntegration.Registration.IShellRegistration>());
            window.Opened += async (_, _) => await _lifetime.ActivateAsync();
            // OS shutdown requests must pass through the same save/discard/cancel guard.
            desktop.ShutdownRequested += (_, args) => { args.Cancel = true; window.Close(); };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            var mainVm = Services.GetRequiredService<MainViewModel>();
            ConfigureHostMainViewModel?.Invoke(mainVm);
            _lifetime = new Services.Lifetime.ApplicationLifetimeCoordinator(mainVm,
                Services.GetRequiredService<Services.AgentBridge.Hosting.AgentBridgeHost>().RetireAsync,
                provider.DisposeAsync, Services.GetRequiredService<Services.Lifetime.ApplicationWorkCoordinator>());
            singleView.MainView = MainWindowComposition.CreateShell(Services, mainVm);
            singleView.MainView.Loaded += async (_, _) => await _lifetime.ActivateAsync();
            singleView.MainView.Unloaded += async (_, _) => await RetireAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
