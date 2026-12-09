using System.Globalization;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Update;
using CAP_DataAccess.Persistence.NativeDesign;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Sharing;

/// <summary>
/// "Open in Lunima Desktop" in the web app: hands the current design to the installed desktop app
/// through a <c>lunima://</c> link and offers the right installer when nothing answers. The click
/// builds the link and launches at once, with no <c>await</c> in between: browsers allow the
/// clipboard write and the external link only while a click is handled.
/// </summary>
public partial class OpenInDesktopViewModel : ObservableObject
{
    private const double BytesPerMegabyte = 1024 * 1024;
    private const string MegabyteFormat = "0";

    private readonly Func<DesignFileData> _captureDesign;
    private readonly Func<string> _appUrl;
    private readonly IUrlLauncher _urls;
    private readonly Func<Task> _downloadDesign;
    private IDesktopLauncher? _launcher;
    private IReleaseCatalog? _releases;
    private Task? _resolving;
    private int _attempt;

    /// <summary>Creates the flow for the design <paramref name="captureDesign"/> returns.</summary>
    /// <param name="captureDesign">Captures the current design.</param>
    /// <param name="appUrl">The web app address a share link points to.</param>
    /// <param name="urls">Opens download pages.</param>
    /// <param name="downloadDesign">Offers the design as a <c>.lun</c> download.</param>
    public OpenInDesktopViewModel(Func<DesignFileData> captureDesign, Func<string> appUrl, IUrlLauncher urls, Func<Task> downloadDesign)
    {
        _captureDesign = captureDesign;
        _appUrl = appUrl;
        _urls = urls;
        _downloadDesign = downloadDesign;
    }

    /// <summary>Raised when the surface showing the flow (flyout, prompt) should close.</summary>
    public event Action? CloseRequested;

    /// <summary>Whether this host can hand designs over (the web app, once connected).</summary>
    [ObservableProperty]
    private bool _isAvailable;

    /// <summary>Where the handoff stands.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpening), nameof(IsOpened), nameof(IsNotDetected), nameof(IsFailed))]
    private OpenInDesktopState _state;

    /// <summary>Whether the canvas banner offering the desktop app shows (a design opened from a link).</summary>
    [ObservableProperty]
    private bool _isBannerVisible;

    /// <summary>Why the last handoff failed.</summary>
    [ObservableProperty]
    private string _failureText = string.Empty;

    /// <summary>The installer for this platform, once the latest release is known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadLabel), nameof(DownloadDetail), nameof(HasDownloadDetail))]
    private DesktopDownload? _download;

    /// <summary>True while the link is out (and before the first click).</summary>
    public bool IsOpening => State is OpenInDesktopState.Opening or OpenInDesktopState.Idle;

    /// <summary>True when the browser's prompt or the app took the focus.</summary>
    public bool IsOpened => State == OpenInDesktopState.Opened;

    /// <summary>True when nothing answered.</summary>
    public bool IsNotDetected => State == OpenInDesktopState.NotDetected;

    /// <summary>True when the design could not be handed over.</summary>
    public bool IsFailed => State == OpenInDesktopState.Failed;

    /// <summary>"Download for Windows (.msi)", or a generic label while the release is unknown.</summary>
    public string DownloadLabel => Download == null
        ? Translate("OpenInDesktop.DownloadApp")
        : Format("OpenInDesktop.DownloadFor", $"{Translate(Download.PlatformKey)} ({Download.FileKind})");

    /// <summary>"v0.22.0 · 84 MB" for the offered installer.</summary>
    public string DownloadDetail => Download == null
        ? string.Empty
        : string.Format(CultureInfo.CurrentCulture, Translate("OpenInDesktop.DownloadDetail"), Download.Version,
            (Download.SizeBytes / BytesPerMegabyte).ToString(MegabyteFormat, CultureInfo.CurrentCulture));

    /// <summary>Whether <see cref="DownloadDetail"/> has anything to show.</summary>
    public bool HasDownloadDetail => Download != null;

    /// <summary>
    /// Makes the flow available; the web host calls this with its launcher and release source. On a
    /// phone or tablet there is no desktop app to open, so the entry points stay hidden.
    /// </summary>
    public void Connect(IDesktopLauncher launcher, IReleaseCatalog releases)
    {
        _launcher = launcher;
        _releases = releases;
        IsAvailable = launcher.Platform != ClientPlatform.Other;
    }

    /// <summary>Shows the canvas banner: the page was opened from a share link.</summary>
    public void OfferForSharedDesign() => IsBannerVisible = IsAvailable;

    /// <summary>Completes once the installer lookup started by "not detected" has finished.</summary>
    public Task WhenDownloadKnownAsync() => _resolving ?? Task.CompletedTask;

    /// <summary>Hands the current design to Lunima Desktop; also "Try again".</summary>
    [RelayCommand]
    private void Open()
    {
        if (_launcher is not { } launcher || State == OpenInDesktopState.Opening)
            return;
        var attempt = ++_attempt;
        State = OpenInDesktopState.Opening;
        try
        {
            var json = ShareLinkViewModel.ToLinkJson(_captureDesign());
            var launch = DesktopLaunchLink.Create(DesignShareLink.Create(_appUrl(), json, fast: true));
            launcher.Launch(launch, outcome => OnOutcome(attempt, outcome));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The user's click must end in a state with a way out, whatever the page or capture threw.
            Fail(Format("OpenInDesktop.CaptureFailed", ex.Message));
        }
    }

    /// <summary>"Nothing opened?": switches to the install offer.</summary>
    [RelayCommand]
    private void ShowInstall()
    {
        ForgetPendingLaunch();
        OfferInstall();
    }

    /// <summary>Downloads the installer for this platform, or opens the release page.</summary>
    [RelayCommand]
    private void DownloadApp()
    {
        ForgetPendingLaunch();
        _urls.Open(Download?.Url ?? DesktopDownloads.ReleasesPage);
    }

    /// <summary>Opens the release page with every platform's download.</summary>
    [RelayCommand]
    private void OtherPlatforms()
    {
        ForgetPendingLaunch();
        _urls.Open(DesktopDownloads.ReleasesPage);
    }

    /// <summary>Offers the design as a <c>.lun</c> file to open in the desktop app by hand.</summary>
    [RelayCommand]
    private Task DownloadDesign()
    {
        ForgetPendingLaunch();
        return _downloadDesign();
    }

    /// <summary>Closes the surface; after a handoff the banner has done its job too.</summary>
    [RelayCommand]
    private void Done()
    {
        if (State == OpenInDesktopState.Opened)
            IsBannerVisible = false;
        CloseRequested?.Invoke();
    }

    /// <summary>Hides the banner for this visit.</summary>
    [RelayCommand]
    private void DismissBanner() => IsBannerVisible = false;

    private void OnOutcome(int attempt, DesktopLaunchOutcome outcome)
    {
        if (attempt != _attempt)
            return;
        switch (outcome)
        {
            case DesktopLaunchOutcome.Opened:
                State = OpenInDesktopState.Opened;
                break;
            case DesktopLaunchOutcome.NotDetected when State == OpenInDesktopState.Opening:
                OfferInstall();
                break;
            case DesktopLaunchOutcome.ClipboardFailed:
                Fail(Translate("OpenInDesktop.ClipboardFailed"));
                break;
        }
    }

    /// <summary>
    /// Once the user acts on the result, a late focus loss (a download prompt, a new tab) says
    /// nothing about the app any more, so the pending launch may no longer report.
    /// </summary>
    private void ForgetPendingLaunch() => _attempt++;

    /// <summary>The app may still answer late (its prompt was read slowly), so the launch keeps listening.</summary>
    private void OfferInstall()
    {
        State = OpenInDesktopState.NotDetected;
        ResolveDownload();
    }

    private void Fail(string reason)
    {
        FailureText = reason;
        State = OpenInDesktopState.Failed;
    }

    private void ResolveDownload()
    {
        if (Download != null || _releases == null || _launcher == null)
            return;
        if (_resolving is { IsCompleted: false })
            return;
        _resolving = ResolveDownloadAsync(_releases, _launcher.Platform);
    }

    /// <summary>
    /// Asks GitHub for the latest release only once nothing answered, never on a plain visit. Without
    /// an answer (offline, rate-limited) the generic button opens the release page, and the next
    /// "not detected" asks again.
    /// </summary>
    private async Task ResolveDownloadAsync(IReleaseCatalog releases, ClientPlatform platform)
    {
        try
        {
            Download = DesktopDownloads.For(platform, await releases.GetLatestReleaseAsync());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            Download = null;
        }
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);

    private static string Format(string key, string value) =>
        string.Format(CultureInfo.CurrentCulture, Translate(key), value);
}
