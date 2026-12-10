using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.PdkOffset;
using CAP_Core.Export;
using CAP_DataAccess.Components.ComponentDraftMapper;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>
/// Registers the PDK offset editor feature: saver, Nazca preview service, and ViewModel.
/// The ViewModel is Singleton so that MainViewModel always receives the same instance —
/// this preserves editor state (loaded PDK, unsaved edits) when the user re-opens the window.
/// </summary>
internal static class PdkOffsetFeatureExtensions
{
    /// <summary>
    /// Adds PDK JSON saving, the Nazca component preview service, and the
    /// <see cref="PdkOffsetEditorViewModel"/> as a singleton.
    /// </summary>
    public static IServiceCollection AddPdkOffsetFeature(this IServiceCollection services)
    {
        services.AddSingleton<PdkJsonSaver>();
        services.AddSingleton<IPdkWriter>(sp => sp.GetRequiredService<PdkJsonSaver>());
        services.AddSingleton<PreviewGeometryCache>();
        services.AddSingleton(sp =>
        {
            var prefs = sp.GetRequiredService<UserPreferencesService>();
            var discovery = sp.GetService<CAP_Core.Export.Contracts.IPythonDiscovery>() ?? new PythonDiscoveryService();
            // Resolution order: validated saved path → nazca-capable discovery → naive PATH
            // fallback, resolved on the first render (off the UI thread), not at composition.
            // A discovered interpreter is never persisted: the preference stays the user's
            // choice, so a stale value still lets the managed Python setup take over.
            var python = prefs.GetCustomPythonPath() ?? PythonResolution.ResolvePythonExecutable();
            var script = PythonResolution.FindScript("render_component_preview.py");
            // Share the DI-registered launch factory so the preview subprocess gets the
            // same platform-aware executable resolution / augmented PATH as everything else.
            var backend = new NazcaComponentPreviewService(
                python, script, launchFactory: sp.GetRequiredService<ProcessLaunchFactory>())
            {
                GeometryCache = sp.GetRequiredService<PreviewGeometryCache>(),
                PythonExecutableResolver = LiveInterpreter(prefs, python, path =>
                    PythonResolution.ValidatedNazcaPython(path, discovery) ?? PythonResolution.DiscoverNazcaPython(discovery)
                    ?? PythonResolution.ResolvePythonExecutable(), resolveFirst: true),
            };
            PreviewBackendConfiguration.Configure(backend, prefs, sp.GetService<PdkManagerViewModel>());
            return backend;
        });
        // gdsfactory override preview (#637): same plumbing, gf renderer + the active
        // (gdsfactory-capable) interpreter. Resolved lazily each time it is used.
        services.AddSingleton(sp =>
        {
            var prefs = sp.GetRequiredService<UserPreferencesService>();
            var python = prefs.GetCustomPythonPath() ?? PythonResolution.ResolvePythonExecutable();
            var script = PythonResolution.FindScript("render_gdsfactory_preview.py");
            var backend = new GdsFactoryComponentPreviewService(
                python, script, launchFactory: sp.GetRequiredService<ProcessLaunchFactory>())
            {
                GeometryCache = sp.GetRequiredService<PreviewGeometryCache>(),
                PythonExecutableResolver = LiveInterpreter(prefs, python,
                    path => path ?? PythonResolution.ResolvePythonExecutable()),
            };
            PreviewBackendConfiguration.Configure(backend, prefs, sp.GetService<PdkManagerViewModel>());
            return backend;
        });
        services.AddSingleton(sp => new PdkOffsetEditorViewModel(
            sp.GetRequiredService<IBundledPdkCatalog>(),
            sp.GetRequiredService<IPdkReader>(),
            sp.GetRequiredService<IPdkWriter>(),
            sp.GetRequiredService<PdkManagerViewModel>(),
            sp.GetRequiredService<NazcaComponentPreviewService>(),
            sp.GetRequiredService<GdsFactoryComponentPreviewService>(),
            // Fork-on-save for bundled PDKs — same store the component editor forks with.
            sp.GetRequiredService<CAP_DataAccess.Components.AddCustomComponent.IUserPdkLibrary>()));

        return services;
    }

    // Discovery can probe several interpreters: repeat it only when the preference changes,
    // including clearing a custom interpreter to return to system-default selection.
    private static Func<string> LiveInterpreter(UserPreferencesService preferences, string initial,
        Func<string?, string> resolve, bool resolveFirst = false)
    {
        var selected = preferences.GetCustomPythonPath();
        var executable = initial;
        var gate = new object();
        var activation = 0;
        var resolvedActivation = resolveFirst ? -1 : 0;
        preferences.PythonInterpreterActivated += () => Interlocked.Increment(ref activation);
        return () =>
        {
            lock (gate)
            {
                var current = preferences.GetCustomPythonPath();
                var currentActivation = Volatile.Read(ref activation);
                if (currentActivation != resolvedActivation || !string.Equals(current, selected, StringComparison.Ordinal))
                {
                    executable = resolve(current);
                    selected = current;
                    resolvedActivation = currentActivation;
                }
                return executable;
            }
        };
    }
}
