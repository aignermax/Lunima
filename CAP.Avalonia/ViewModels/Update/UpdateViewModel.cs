using Avalonia.Controls.ApplicationLifetimes;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.Services.Update;
using CAP_Core.Update;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Reflection;

namespace CAP.Avalonia.ViewModels.Update;

/// <summary>
/// ViewModel for the software update panel.
/// Handles checking GitHub releases for newer versions, downloading the platform installer,
/// and installing it with graceful application shutdown.
/// </summary>
public partial class UpdateViewModel : ObservableObject
{
    private readonly IReleaseCatalog _updateChecker;
    private readonly IUpdatePreparation _downloader;
    private readonly IUpdatePreferences _preferences;
    private readonly IUrlLauncher _urlLauncher;
    private readonly IInstaller _installer;
    private readonly SemanticVersion _currentVersion;

    private GitHubReleaseInfo? _availableRelease;
    private readonly UpdateWorkScope _work = new();

    /// <summary>Retires manual network work without awaiting the install command that initiates shutdown.</summary>
    public Task StopAsync() => _work.StopAsync();

    /// <summary>Desktop host's save/discard/cancel guard, awaited before starting an updater.</summary>
    public Func<Task<bool>>? ConfirmShutdownAsync { get; set; }

    /// <summary>Closes the already-approved window without prompting a second time.</summary>
    public Action? ShutdownAfterConfirmation { get; set; }

    /// <summary>Drains application work after a successful installer launch, before forced shutdown.</summary>
    public Func<Task>? RetireBeforeShutdownAsync { get; set; }

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _isChecking;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private bool _updateAvailable;

    /// <summary>
    /// Headline shown in the update banner, contrasting both versions once each —
    /// "Update available: v{current} → v{latest}". Avoids the previous redundancy
    /// where the new version was restated in a second status line.
    /// </summary>
    [ObservableProperty]
    private string _latestVersionText = "";

    [ObservableProperty]
    private string _releaseNotes = "";

    /// <summary>
    /// Settings → Updates → "Receive pre-release versions": also offer preview builds from
    /// <c>dev</c>. Persisted immediately; off by default.
    /// </summary>
    [ObservableProperty]
    private bool _receivePrereleaseUpdates;

    /// <summary>Gets the current application version as a localized display string.</summary>
    public string CurrentVersionText => string.Format(
        LocalizationService.Instance.Translate("Settings.Updates.CurrentVersion"), _currentVersion);

    /// <summary>Initializes a new instance of <see cref="UpdateViewModel"/>.</summary>
    public UpdateViewModel(
        IReleaseCatalog updateChecker,
        IUpdatePreparation downloader,
        IUpdatePreferences preferences,
        IUrlLauncher urlLauncher,
        IInstaller installer)
    {
        _updateChecker = updateChecker;
        _downloader = downloader;
        _preferences = preferences;
        _urlLauncher = urlLauncher;
        _installer = installer;
        _currentVersion = ResolveCurrentVersion();
        _receivePrereleaseUpdates = preferences.GetReceivePrereleaseUpdates();
    }

    /// <summary>
    /// Persists the channel choice. Leaving the pre-release channel withdraws an offered preview
    /// build; the installed version stays until a newer stable release is published.
    /// </summary>
    partial void OnReceivePrereleaseUpdatesChanged(bool value)
    {
        _preferences.SetReceivePrereleaseUpdates(value);
        if (value || _availableRelease?.IsPrerelease != true || IsDownloading) return;
        _availableRelease = null;
        UpdateAvailable = false;
    }

    /// <summary>
    /// Checks GitHub for a newer release. Updates state to reflect whether
    /// an update is available. Skips versions the user has already dismissed.
    /// </summary>
    [RelayCommand]
    private async Task CheckForUpdates()
    {
        if (_work.IsRetired || IsChecking || IsDownloading) return;

        IsChecking = true;
        UpdateAvailable = false;
        StatusText = LocalizationService.Instance.Translate("Update.Checking");

        try
        {
            var release = await _work.CheckAsync(token => _updateChecker.GetLatestReleaseAsync(token));
            if (_work.IsRetired) return;
            if (release == null)
            {
                StatusText = LocalizationService.Instance.Translate("Update.NoServer");
                return;
            }

            var releaseVersion = release.ParsedVersion;

            if (!ReleaseAssetPolicy.IsNewerThan(release, _currentVersion))
            {
                StatusText = string.Format(
                    LocalizationService.Instance.Translate("Update.UpToDate"), releaseVersion ?? _currentVersion);
                return;
            }

            // Manual check: always show updates, even if previously skipped
            // (User explicitly wants to check, so honor that intent)
            _availableRelease = release;
            LatestVersionText = $"Update available: v{_currentVersion} → v{releaseVersion}";
            ReleaseNotes = TruncateReleaseNotes(release.Body);
            UpdateAvailable = true;
            // The headline already states the version transition; keep the live status line
            // empty here so it isn't a redundant echo (it carries download progress later).
            StatusText = string.Empty;
        }
        catch (OperationCanceledException) when (_work.IsRetired) { }
        catch (Exception ex)
        {
            if (_work.IsRetired) return;
            StatusText = string.Format(
                LocalizationService.Instance.Translate("Update.CheckFailed"), ex.Message);
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>
    /// Downloads the update and applies it. When the app can update in place (installed from a
    /// writable location and the release ships an auto-update archive) it downloads that archive,
    /// launches a detached updater that swaps the installation and relaunches the new version, then
    /// quits. Otherwise it falls back to the manual installer / releases page so the user is never
    /// left without a path forward.
    /// </summary>
    [RelayCommand]
    private async Task InstallUpdate()
    {
        if (_work.IsRetired || _availableRelease == null || IsDownloading) return;

        var canSelfUpdate = _installer.CanInstallInPlace(out _);
        var autoUpdateAsset = canSelfUpdate ? ReleaseAssetPolicy.FindAutoUpdateAsset(_availableRelease) : null;

        // Fall back to the manual installer (macOS .dmg, Windows .msi, …) when in-place update
        // isn't possible or the release carries no auto-update archive.
        var asset = autoUpdateAsset ?? ReleaseAssetPolicy.FindPlatformAsset(_availableRelease);
        var selfUpdate = autoUpdateAsset != null;

        if (asset == null)
        {
            OpenReleasesPageInBrowser();
            return;
        }

        IsDownloading = true;
        DownloadProgress = 0;
        StatusText = selfUpdate ? "Downloading update..." : "Downloading installer...";

        IUpdateDownload download;
        try
        {
            var progress = new Progress<double>(p =>
            {
                if (_work.IsRetired) return;
                DownloadProgress = p;
                // Progress callbacks run off the UI thread; guard on IsDownloading so a late one
                // can't clobber the terminal status set after the download finishes.
                if (IsDownloading)
                    StatusText = string.Format(
                        LocalizationService.Instance.Translate("Update.Downloading"), p.ToString("P0"));
            });

            download = await _work.PrepareAsync(token => _downloader.DownloadInstallerAsync(
                _availableRelease, asset, _currentVersion, progress, token));
        }
        catch (OperationCanceledException) when (_work.IsRetired) { return; }
        catch (InvalidDataException)
        {
            if (_work.IsRetired) return;
            // Missing or invalid publisher evidence never reaches an executable path.
            OpenReleasesPageInBrowser();
            return;
        }
        catch (Exception ex)
        {
            if (_work.IsRetired) return;
            // A failed download has no side effects — the user can simply click Install again.
            StatusText = string.Format(
                LocalizationService.Instance.Translate("Update.DownloadFailed"), ex.Message);
            return;
        }
        finally
        {
            IsDownloading = false;
        }

        try
        {
            if (_work.IsRetired) return;
            if (selfUpdate)
            {
                if (ConfirmShutdownAsync != null && !await ConfirmShutdownAsync())
                {
                    StatusText = string.Empty;
                    return;
                }
                if (_work.IsRetired) return;
                await ApplySelfUpdateAsync(download);
                return;
            }

            try
            {
                await download.ValidateAsync();
                if (_work.IsRetired) return;
                StatusText = LocalizationService.Instance.Translate("Update.DownloadComplete");
                // A manual installer or revealed file must remain available to its new owner.
                download.HandOffToInstaller();
                await OpenDownloadedInstallerAsync(download.Path);
            }
            catch (Exception error)
            {
                if (_work.IsRetired) return;
                StatusText = string.Format(LocalizationService.Instance.Translate("Update.UpdateFailed"), error.Message);
            }
        }
        finally { _work.Release(download); }
    }

    /// <summary>
    /// Swaps the installation in place and relaunches: the detached updater waits for this
    /// process to exit before replacing files, so the app shuts down right after launching it.
    /// When the updater cannot be launched the app keeps running — never quit into a broken swap.
    /// </summary>
    private async Task ApplySelfUpdateAsync(IUpdateDownload download)
    {
        StatusText = LocalizationService.Instance.Translate("Update.Installing");
        try
        {
            await download.ValidateAsync();
            if (_work.IsRetired) return;
            _installer.LaunchUpdater(download.Path);
            download.HandOffToInstaller();
        }
        catch (Exception ex)
        {
            if (_work.IsRetired) return;
            StatusText = string.Format(
                LocalizationService.Instance.Translate("Update.UpdateFailed"), ex.Message);
            return;
        }
        await ShutdownAfterRetirementAsync();
    }

    /// <summary>
    /// Opens the downloaded installer. When opening fails, the file is already on disk, so the
    /// user is pointed at it (status text + reveal in file manager) instead of being sent to
    /// re-download it from the releases page.
    /// </summary>
    private async Task OpenDownloadedInstallerAsync(string installerPath)
    {
        try
        {
            _urlLauncher.OpenFileOrDirectory(installerPath);
        }
        catch (Exception)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("Update.OpenFailed"), installerPath);
            TryRevealInstaller(installerPath);
            return;
        }
        await ShowPostDownloadGuidanceAsync();
    }

    private void TryRevealInstaller(string installerPath)
    {
        try
        {
            _urlLauncher.RevealInFileManager(installerPath);
        }
        catch (Exception)
        {
            // The status line already names the full path, so the user can still find the file.
        }
    }

    /// <summary>Opens the GitHub releases page for the available release in the default browser.</summary>
    private void OpenReleasesPageInBrowser()
    {
        StatusText = LocalizationService.Instance.Translate("Update.OpeningReleases");
        try
        {
            _urlLauncher.Open(BuildReleaseUrl(_availableRelease!.TagName));
        }
        catch (Exception ex)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("Status.CouldNotOpenBrowser"), ex.Message);
        }
    }

    /// <summary>
    /// Persists this version as skipped so the user is not prompted again.
    /// </summary>
    [RelayCommand]
    private void SkipThisVersion()
    {
        if (_availableRelease?.ParsedVersion == null) return;

        _preferences.SetSkippedUpdateVersion(_availableRelease.ParsedVersion);
        UpdateAvailable = false;
        StatusText = string.Format(
            LocalizationService.Instance.Translate("Update.VersionSkipped"), _availableRelease.ParsedVersion);
        _availableRelease = null;
    }

    /// <summary>
    /// Hides the update panel without skipping — the user will be prompted again next time.
    /// </summary>
    [RelayCommand]
    private void RemindLater()
    {
        UpdateAvailable = false;
        StatusText = LocalizationService.Instance.Translate("Update.RemindAgain");
    }

    /// <summary>
    /// Marks today as skipped so the startup notification is suppressed until tomorrow.
    /// </summary>
    [RelayCommand]
    private void SkipForToday()
    {
        _preferences.SkipToday();
        UpdateAvailable = false;
        StatusText = LocalizationService.Instance.Translate("Update.SuppressedToday");
        _availableRelease = null;
    }

    /// <summary>
    /// Runs on app startup: checks for updates non-blockingly and shows the notification
    /// banner only when an update is available and the user has not skipped today or
    /// permanently skipped this version.
    /// </summary>
    public async Task CheckForUpdatesOnStartupAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_work.IsRetired) return;
        if (!_preferences.ShouldCheckToday()) return;
        if (IsChecking || IsDownloading) return;

        IsChecking = true;
        try
        {
            var release = await _work.CheckAsync(token => _updateChecker.GetLatestReleaseAsync(token), cancellationToken);
            if (_work.IsRetired) return;
            cancellationToken.ThrowIfCancellationRequested();
            if (release == null) return;
            if (!ReleaseAssetPolicy.IsNewerThan(release, _currentVersion)) return;

            var skipped = _preferences.GetSkippedUpdateVersion();
            if (skipped != null && release.ParsedVersion != null && skipped >= release.ParsedVersion) return;

            _availableRelease = release;
            LatestVersionText = $"Update available: v{_currentVersion} → v{release.ParsedVersion}";
            ReleaseNotes = TruncateReleaseNotes(release.Body);
            UpdateAvailable = true;
            StatusText = string.Empty;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Application retirement is silent and cannot publish a late startup banner.
        }
        catch
        {
            // Startup check failures are silent — don't disturb the user
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>
    /// After the installer is opened, either quits (Windows, where msiexec replaces the running
    /// binary) or leaves the app running with platform-specific guidance.
    /// </summary>
    private async Task ShowPostDownloadGuidanceAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            await ShutdownAfterRetirementAsync();
            return;
        }

        StatusText = BuildPostDownloadGuidance(OperatingSystem.IsMacOS());
    }

    /// <summary>
    /// Guidance shown after the installer was opened on non-Windows platforms. The macOS build
    /// is not yet Apple-notarized, and macOS 15+ no longer offers the right-click → Open
    /// Gatekeeper override, so the unsigned app must be approved via System Settings →
    /// Privacy &amp; Security → "Open Anyway". Approval must happen on the copy in Applications
    /// because the quarantine attribute travels with the app when dragged out of the disk image.
    /// </summary>
    internal static string BuildPostDownloadGuidance(bool isMacOS) =>
        isMacOS
            ? "Update downloaded. Drag Lunima from the disk image to Applications and open it "
              + "once — macOS will block the unsigned app. Allow it under System Settings → "
              + "Privacy & Security → 'Open Anyway' (on macOS 14 and older, right-click the app "
              + "and choose Open instead)."
            : "Update downloaded. Extract the archive and replace your installation to finish updating.";

    private static string BuildReleaseUrl(string tagName) =>
        $"https://github.com/aignermax/Lunima/releases/tag/{tagName}";

    private static SemanticVersion ResolveCurrentVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return InstalledVersion.Resolve(informational, assembly.GetName().Version);
    }

    private static string TruncateReleaseNotes(string notes)
    {
        const int MaxLength = 800;
        if (notes.Length <= MaxLength) return notes;
        return notes[..MaxLength] + "\n\n[... see full release notes on GitHub]";
    }

    private async Task ShutdownAfterRetirementAsync()
    {
        if (RetireBeforeShutdownAsync != null) await RetireBeforeShutdownAsync();
        if (ShutdownAfterConfirmation != null) ShutdownAfterConfirmation();
        else ShutdownApplication();
    }

    private static void ShutdownApplication()
    {
        var app = global::Avalonia.Application.Current;
        if (app?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
            return;
        }

        // A running app with a non-desktop lifetime (e.g. a single-view host): the detached updater
        // is already waiting for this process to exit, so exit hard rather than leaving it to time
        // out. Gate on the LIFETIME, not on Application.Current: headless unit-test sessions
        // (Avalonia.Headless.XUnit) set Application.Current process-wide but never assign a
        // lifetime, so exiting on a mere non-null Application intermittently killed the xUnit
        // test host ("Test host process crashed") whenever this ran after any [AvaloniaFact].
        if (app?.ApplicationLifetime is not null)
            Environment.Exit(0);
    }
}
