using CAP.Avalonia.DI;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using CAP_Core.Export.PythonEnvironmentManager;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;

namespace UnitTests.Export.PythonEnvironmentManager;

/// <summary>
/// The Linux field scenario in the app's composition order: the preview backend is resolved by
/// the window composition before the shell starts the managed Python setup.
/// </summary>
public sealed class PythonStartupCompositionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "python-composition-" + Guid.NewGuid().ToString("N"));
    private readonly UserPreferencesService _preferences;
    private readonly PythonEnvironmentRegistry _registry;
    private readonly FakePythonProvisioner _installer = new();
    private readonly Mock<IPythonDiscovery> _discovery = new();

    public PythonStartupCompositionTests()
    {
        Directory.CreateDirectory(_root);
        _preferences = new UserPreferencesService(Path.Combine(_root, "prefs.json"));
        _registry = new PythonEnvironmentRegistry(Path.Combine(_root, "envs.json"));
        _registry.OnActiveEnvironmentChanged = _preferences.SetCustomPythonPath;
    }

    private string Interpreter(string name)
    {
        var path = Path.Combine(_root, name, OperatingSystem.IsWindows() ? "python.exe" : "python3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private void Reports(string path, string? nazca, string? gdsFactory = null) =>
        _discovery.Setup(d => d.CheckPythonInstallation(path, It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PythonInstallation { Path = path, NazcaVersion = nazca, GdsFactoryVersion = gdsFactory });

    private NazcaComponentPreviewService ComposePreview(ServiceProvider provider) =>
        provider.GetRequiredService<NazcaComponentPreviewService>();

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_preferences);
        services.AddSingleton(ProcessLaunchFactory.CreateDefault());
        services.AddSingleton(_discovery.Object);
        services.AddPdkOffsetFeature();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task DeletedVenvPreference_WithNazcaOnlySystemPython_ActivatesManagedEnvironment()
    {
        var deleted = Path.Combine(_root, "deleted-venv", "bin", "python");
        _preferences.SetCustomPythonPath(deleted);
        var system = Interpreter("system");
        Reports(system, "0.6.1");
        _discovery.Setup(d => d.FindFirstNazcaPythonPathAsync(It.IsAny<CancellationToken>())).ReturnsAsync(system);
        using var provider = BuildServices();

        var preview = ComposePreview(provider);
        preview.PythonExecutableResolver!().ShouldBe(system, "the session may render with the found interpreter");
        _preferences.GetCustomPythonPath().ShouldBe(deleted, "a found interpreter is not persisted");

        var startup = new PythonStartupViewModel(_registry, _preferences, _installer,
            new ManagedPythonEnvironmentOptions(_root), _discovery.Object);
        var attempt = startup.StartOnceAsync();
        _installer.Finish();
        await attempt;

        _registry.GetActive().ShouldNotBeNull();
        _preferences.GetCustomPythonPath().ShouldBe(_registry.GetActive()!.PythonExecutable);
        startup.HasManagedAlternative.ShouldBeFalse();
    }

    [Fact]
    public void PersistedSystemPythonThatLostNazca_IsNotTrustedForPreviews()
    {
        var system = Interpreter("system");
        var nazca = Interpreter("nazca");
        _preferences.SetCustomPythonPath(system);
        Reports(system, null);
        Reports(nazca, "0.6.1");
        _discovery.Setup(d => d.FindFirstNazcaPythonPathAsync(It.IsAny<CancellationToken>())).ReturnsAsync(nazca);
        using var provider = BuildServices();

        ComposePreview(provider).PythonExecutableResolver!().ShouldBe(nazca);
        _preferences.GetCustomPythonPath().ShouldBe(system);
    }

    public void Dispose() => Directory.Delete(_root, true);
}
