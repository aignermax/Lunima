using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager;
using CAP_Core.Export.Contracts;
using CAP_Core.Export.PythonEnvironmentManager;
using Moq;
using Shouldly;

namespace UnitTests.Export.PythonEnvironmentManager;

/// <summary>
/// First-start setup must not stop silently behind a stale or incomplete interpreter preference,
/// and must stay visible, cancellable and retryable.
/// </summary>
public sealed class PythonStartupRecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "python-recovery-" + Guid.NewGuid().ToString("N"));
    private readonly UserPreferencesService _preferences;
    private readonly PythonEnvironmentRegistry _registry;
    private readonly FakePythonProvisioner _installer = new();
    private readonly Mock<IPythonDiscovery> _discovery = new();

    public PythonStartupRecoveryTests()
    {
        Directory.CreateDirectory(_root);
        _preferences = new UserPreferencesService(Path.Combine(_root, "prefs.json"));
        _registry = new PythonEnvironmentRegistry(Path.Combine(_root, "envs.json"));
        _registry.OnActiveEnvironmentChanged = _preferences.SetCustomPythonPath;
    }

    private PythonStartupViewModel Create() => new(_registry, _preferences, _installer,
        new ManagedPythonEnvironmentOptions(_root), _discovery.Object);

    private string ExternalInterpreter()
    {
        var path = Path.Combine(_root, "system", OperatingSystem.IsWindows() ? "python.exe" : "python3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private void DiscoveryReports(PythonInstallation? installation) =>
        _discovery.Setup(d => d.CheckPythonInstallation(It.IsAny<string>(), It.IsAny<string>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(installation);

    [Fact]
    public async Task StalePreference_ToDeletedInterpreter_ProvisionsAndActivatesManagedEnvironment()
    {
        var gone = Path.Combine(_root, "deleted-venv", "bin", "python");
        _preferences.SetCustomPythonPath(gone);
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        _installer.Installs.ShouldBe(1);
        _installer.Finish();
        await attempt;
        _registry.GetActive().ShouldNotBeNull();
        _preferences.GetCustomPythonPath().ShouldBe(_registry.GetActive()!.PythonExecutable);
        _discovery.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WorkingExternalInterpreter_WithNazcaAndGdsFactory_IsKeptWithoutInstall()
    {
        var external = ExternalInterpreter();
        _preferences.SetCustomPythonPath(external);
        DiscoveryReports(new PythonInstallation { Path = external, NazcaVersion = "0.6.1", GdsFactoryVersion = "9.0" });
        await Create().StartOnceAsync();
        _installer.Installs.ShouldBe(0);
        _preferences.GetCustomPythonPath().ShouldBe(external);
    }

    [Fact]
    public async Task ExternalInterpreterWithoutGdsFactory_GetsManagedAlternative_SelectionKeptUntilUserSwitches()
    {
        var external = ExternalInterpreter();
        _preferences.SetCustomPythonPath(external);
        DiscoveryReports(new PythonInstallation { Path = external, NazcaVersion = "0.6.1" });
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        _installer.Finish();
        await attempt;
        _installer.Installs.ShouldBe(1);
        _preferences.GetCustomPythonPath().ShouldBe(external);
        startup.HasManagedAlternative.ShouldBeTrue();
        startup.UseManagedEnvironmentCommand.Execute(null);
        _preferences.GetCustomPythonPath().ShouldBe(_registry.GetActive()!.PythonExecutable);
        startup.HasManagedAlternative.ShouldBeFalse();
    }

    [Fact]
    public async Task ManagedAlternative_IsWithdrawnWhenUserPicksAnotherInterpreter()
    {
        var external = ExternalInterpreter();
        _preferences.SetCustomPythonPath(external);
        DiscoveryReports(new PythonInstallation { Path = external, NazcaVersion = "0.6.1" });
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        _installer.Finish();
        await attempt;
        startup.HasManagedAlternative.ShouldBeTrue();

        _preferences.SetCustomPythonPath("/opt/other/bin/python3");
        startup.HasManagedAlternative.ShouldBeFalse();
        startup.UseManagedEnvironmentCommand.CanExecute(null).ShouldBeFalse();
        startup.UseManagedEnvironmentCommand.Execute(null);
        _preferences.GetCustomPythonPath().ShouldBe("/opt/other/bin/python3");
    }

    [Fact]
    public async Task ExternalInterpreterThatNoLongerStarts_IsReplacedByManagedEnvironment()
    {
        _preferences.SetCustomPythonPath(ExternalInterpreter());
        DiscoveryReports(null);
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        _installer.Finish();
        await attempt;
        startup.HasManagedAlternative.ShouldBeFalse();
        _preferences.GetCustomPythonPath().ShouldBe(_registry.GetActive()!.PythonExecutable);
    }

    [Fact]
    public async Task ExternalProbeTimeout_KeepsSelectionAndInstallsNothing()
    {
        var external = ExternalInterpreter();
        _preferences.SetCustomPythonPath(external);
        _discovery.Setup(d => d.CheckPythonInstallation(It.IsAny<string>(), It.IsAny<string>(), true, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("probe"));
        var startup = Create();
        await startup.StartOnceAsync();
        _installer.Installs.ShouldBe(0);
        startup.HasError.ShouldBeFalse();
        _preferences.GetCustomPythonPath().ShouldBe(external);
    }

    [Fact]
    public async Task Progress_ReportsPercentFromProvisioner()
    {
        // Report synchronously, as on the UI thread; the test runner's own context would post.
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        PythonStartupViewModel startup;
        Task attempt;
        try
        {
            startup = Create();
            attempt = startup.StartOnceAsync();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        ((IProgress<PythonSetupProgress>)_installer.Progress!).Report(new PythonSetupProgress(45));
        startup.ProgressPercent.ShouldBe(45);
        ((IProgress<PythonSetupProgress>)_installer.Progress!).Report(new PythonSetupProgress(140));
        startup.ProgressPercent.ShouldBe(100);
        _installer.Finish();
        await attempt;
    }

    [Fact]
    public async Task UserCancel_StopsWithoutErrorOrActivation_AndCanBeResumed()
    {
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        startup.CancelSetupCommand.CanExecute(null).ShouldBeTrue();
        startup.CancelSetupCommand.Execute(null);
        await attempt;
        _installer.LastToken.IsCancellationRequested.ShouldBeTrue();
        startup.IsRunning.ShouldBeFalse();
        startup.HasError.ShouldBeFalse();
        startup.WasCancelled.ShouldBeTrue();
        _registry.GetActive().ShouldBeNull();
        startup.RetryCommand.CanExecute(null).ShouldBeTrue();

        _installer.Completion = new();
        var resumed = startup.RetryCommand.ExecuteAsync(null);
        startup.WasCancelled.ShouldBeFalse();
        _installer.Finish();
        await resumed;
        _registry.GetActive().ShouldNotBeNull();
    }

    [Fact]
    public async Task UserCancel_IsRetriedOnNextStart()
    {
        var first = Create();
        var attempt = first.StartOnceAsync();
        first.CancelSetupCommand.Execute(null);
        await attempt;
        _installer.Completion = new();
        var second = Create().StartOnceAsync();
        _installer.Installs.ShouldBe(2);
        _installer.Finish();
        await second;
        _registry.GetActive().ShouldNotBeNull();
    }

    [Fact]
    public async Task Failure_IsSurfacedWithTheProvisionerMessage_NotSwallowed()
    {
        var startup = Create();
        var attempt = startup.StartOnceAsync();
        _installer.Completion.SetException(new InvalidOperationException("uv pip install failed (exit 2): no wheel for klayout"));
        await attempt;
        startup.HasError.ShouldBeTrue();
        startup.ErrorText.ShouldContain("no wheel for klayout");
        startup.WasCancelled.ShouldBeFalse();
        _registry.GetAll().Single().Status.ShouldBe(PythonEnvironmentStatus.Broken);
    }

    public void Dispose() => Directory.Delete(_root, true);
}
