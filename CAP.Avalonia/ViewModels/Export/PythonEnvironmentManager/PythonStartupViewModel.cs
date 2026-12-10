using CAP_Core.Export.Contracts;
using CAP_Core.Preferences;
using CAP_Core.Export.PythonEnvironmentManager;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager;

/// <summary>
/// One background setup attempt per desktop start, with an explicit retry after failure or
/// cancellation. A failed or cancelled attempt is retried on the next start.
/// </summary>
public partial class PythonStartupViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IPythonEnvironmentRegistry _registry;
    private readonly IPythonInterpreterPreferences _preferences;
    private readonly IManagedPythonProvisioner _provisioner;
    private readonly IPythonDiscovery? _discovery;
    private readonly string _root;
    private readonly string _defaultVersion;
    private readonly string _defaultName;
    private readonly CancellationTokenSource _shutdown = new();
    private CancellationTokenSource? _attemptCancellation;
    private Task? _attempt;
    private Task? _cancellation;
    private Task? _retirement;
    private bool _retired;
    private int _generation;
    private string? _alternativeName;
    private string? _alternativeFor;

    /// <param name="registry">Managed environments and the active selection.</param>
    /// <param name="preferences">The persisted interpreter preference.</param>
    /// <param name="provisioner">Creates and verifies managed environments.</param>
    /// <param name="options">Managed directory, default Python version and environment name.</param>
    /// <param name="discovery">Probes a selected external interpreter; without it such an
    /// interpreter is kept unless its file is gone.</param>
    public PythonStartupViewModel(IPythonEnvironmentRegistry registry, IPythonInterpreterPreferences preferences,
        IManagedPythonProvisioner provisioner, ManagedPythonEnvironmentOptions options,
        IPythonDiscovery? discovery = null)
    {
        _registry = registry;
        _preferences = preferences;
        _provisioner = provisioner;
        _discovery = discovery;
        _root = options.EnvironmentsRoot;
        _defaultVersion = options.DefaultPythonVersion;
        _defaultName = options.DefaultEnvironmentName;
        _preferences.PythonInterpreterActivated += WithdrawStaleAlternative;
    }

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RetryCommand), nameof(CancelSetupCommand))]
    private bool _isRunning;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RetryCommand))] private bool _hasError;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RetryCommand))] private bool _wasCancelled;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(UseManagedEnvironmentCommand))]
    private bool _hasManagedAlternative;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private int _progressPercent;
    [ObservableProperty] private string _errorText = "";

    /// <summary>Automatic startup is bounded to one attempt; failures remain explicitly retryable.</summary>
    public Task StartOnceAsync() => _retired ? Task.CompletedTask : _attempt ??= RunAsync();
    private bool CanRetry() => (HasError || WasCancelled) && !IsRunning && !_retired;
    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task Retry() => _attempt = RunAsync();

    /// <summary>Stops the running attempt on the user's request; the next start tries again.</summary>
    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void CancelSetup() => _attemptCancellation?.Cancel();

    /// <summary>Selects the managed environment prepared next to a selected interpreter that lacks packages.</summary>
    [RelayCommand(CanExecute = nameof(HasManagedAlternative))]
    private void UseManagedEnvironment()
    {
        if (_alternativeName != null) _registry.SetActive(_alternativeName);
        HasManagedAlternative = false;
    }

    /// <summary>Cancels downloads and child processes when the desktop exits.</summary>
    public void Cancel()
    {
        _retired = true;
        _cancellation ??= _shutdown.CancelAsync();
        RetryCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Stops automatic setup or a user retry and awaits its actual process/download cleanup.</summary>
    public Task StopAsync() => _retirement ??= StopCoreAsync();
    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task StopCoreAsync()
    {
        Cancel();
        try { await Task.WhenAll(_cancellation!, _attempt ?? Task.CompletedTask); }
        finally
        {
            _preferences.PythonInterpreterActivated -= WithdrawStaleAlternative;
            _shutdown.Dispose();
        }
    }

    private async Task RunAsync()
    {
        if (_retired || _shutdown.IsCancellationRequested || IsRunning) return;
        var preferred = _preferences.GetCustomPythonPath();
        var selected = _registry.GetAll().FirstOrDefault(e => SamePath(e.PythonExecutable, preferred));
        IsRunning = true;
        var generation = ++_generation;
        (ProgressText, ProgressPercent, HasError, ErrorText, WasCancelled) = ("", 0, false, "", false);
        ClearAlternative();
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _attemptCancellation = attempt;
        var token = attempt.Token;
        PythonEnvironment? target = null;
        try
        {
            var external = selected == null && !string.IsNullOrWhiteSpace(preferred)
                ? await ProbeExternalAsync(preferred!, token) : ExternalInterpreterState.Unknown;
            var action = PythonStartupPlanner.Decide(preferred, selected != null, external);
            if (action == PythonStartupAction.KeepExternal) return;
            target = await FindReadyAsync(selected, token);
            if (target == null)
            {
                target = PrepareTarget(selected);
                await ProvisionAsync(target, generation, token);
            }
            token.ThrowIfCancellationRequested();
            target.Status = PythonEnvironmentStatus.Healthy;
            _registry.AddOrUpdate(target);
            if (!SamePath(_preferences.GetCustomPythonPath(), preferred)) return; // the user chose meanwhile
            if (action == PythonStartupAction.ProvisionKeepSelection) OfferAlternative(target);
            else _registry.SetActive(target.Name);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            WasCancelled = !_shutdown.IsCancellationRequested;
        }
        catch (Exception ex) { Fail(target, ex); }
        finally
        {
            _attemptCancellation = null;
            IsRunning = false;
        }
    }

    private async Task<PythonEnvironment?> FindReadyAsync(PythonEnvironment? selected, CancellationToken token)
    {
        var candidates = selected == null ? _registry.GetAll().ToArray() : new[] { selected };
        foreach (var candidate in candidates)
            if (await _provisioner.IsReadyAsync(candidate, token)) return candidate;
        return null;
    }

    private PythonEnvironment PrepareTarget(PythonEnvironment? selected)
    {
        var target = selected ?? _registry.GetAll().FirstOrDefault(e => e.Name == _defaultName)
            ?? new PythonEnvironment { Name = _defaultName, VenvPath = Path.Combine(_root, _defaultName) };
        if (!EnvironmentNaming.IsInsideDirectory(_root, target.VenvPath))
            throw new InvalidOperationException("Automatic setup can only repair environments inside Lunima's managed directory.");
        _registry.AddOrUpdate(target);
        return target;
    }

    private async Task ProvisionAsync(PythonEnvironment target, int generation, CancellationToken token)
    {
        bool Current() => !_retired && IsRunning && generation == _generation;
        var progress = new SetupProgress(m => { if (Current()) ProgressText = m; },
            p => { if (Current()) ProgressPercent = Math.Clamp(p, 0, 100); });
        await _provisioner.ProvisionAsync(target, _defaultVersion, progress, token);
        if (!await _provisioner.IsReadyAsync(target, token))
            throw new InvalidOperationException(target.LastError ?? "The Python environment is missing required preview packages.");
    }

    private async Task<ExternalInterpreterState> ProbeExternalAsync(string path, CancellationToken token)
    {
        if (Path.IsPathRooted(path) && !File.Exists(path)) return ExternalInterpreterState.Missing;
        if (_discovery == null) return ExternalInterpreterState.Unknown;
        try
        {
            var found = await _discovery.CheckPythonInstallation(path, "Selected", probeGdsFactory: true, token);
            // An interpreter that no longer starts (e.g. a venv whose base Python was removed) is stale.
            if (found == null) return ExternalInterpreterState.Missing;
            return found is { HasNazca: true, GdsFactoryVersion: not null }
                ? ExternalInterpreterState.Usable : ExternalInterpreterState.LacksPackages;
        }
        catch (TimeoutException) { return ExternalInterpreterState.Unknown; }
    }

    private void OfferAlternative(PythonEnvironment target)
    {
        _alternativeName = target.Name;
        _alternativeFor = _preferences.GetCustomPythonPath();
        HasManagedAlternative = true;
    }

    private void ClearAlternative()
    {
        _alternativeName = null;
        _alternativeFor = null;
        HasManagedAlternative = false;
    }

    // The offer replaces one specific interpreter; once the user picked another, it must not overwrite that.
    private void WithdrawStaleAlternative()
    {
        if (HasManagedAlternative && !SamePath(_preferences.GetCustomPythonPath(), _alternativeFor))
            ClearAlternative();
    }

    private void Fail(PythonEnvironment? target, Exception ex)
    {
        if (target != null)
        {
            target.Status = PythonEnvironmentStatus.Broken;
            target.LastError = ex.Message;
            try { _registry.AddOrUpdate(target); } catch { /* retain the original actionable error */ }
        }
        ErrorText = ex.Message;
        HasError = true;
    }

    private static bool SamePath(string? a, string? b) => string.Equals(a, b,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Text and percent sink that, like <see cref="Progress{T}"/>, posts to the creating context.</summary>
    private sealed class SetupProgress(Action<string> text, Action<int> percent)
        : IProgress<string>, IProgress<PythonSetupProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        public void Report(string value) => Post(() => text(value));
        public void Report(PythonSetupProgress value) => Post(() => percent(value.Percent));
        private void Post(Action action)
        {
            if (_context == null) action();
            else _context.Post(_ => action(), null);
        }
    }
}
