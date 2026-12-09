using System.Globalization;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Home;

namespace CAP.Avalonia.ViewModels.Sharing;

/// <summary>
/// Opens what the app was started or activated with (see <see cref="LaunchRequestParser"/>): a
/// design file, a design carried by a link, or one handed over on the clipboard by the web app.
/// Requests that arrive before the editor has finished its startup open wait for it, so a link
/// reaching a just-started app is never lost or opened into a half-wired editor.
/// </summary>
public sealed class LaunchRequestOpener
{
    private readonly HomeViewModel _home;
    private readonly Action<string> _reportStatus;
    private readonly Action<string> _reportProblem;
    private const int ClipboardAttempts = 3;
    private static readonly TimeSpan ClipboardRetryDelay = TimeSpan.FromMilliseconds(200);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LaunchRequest? _pending;
    private bool _ready;

    /// <summary>Creates the opener over the Home card's open actions.</summary>
    /// <param name="home">Opens files and copies, and reopens the last project.</param>
    /// <param name="reportStatus">Shows a status-bar message.</param>
    /// <param name="reportProblem">Reports a failure where it stays visible (the error console).</param>
    public LaunchRequestOpener(HomeViewModel home, Action<string> reportStatus, Action<string> reportProblem)
    {
        _home = home;
        _reportStatus = reportStatus;
        _reportProblem = reportProblem;
    }

    /// <summary>Reads text from the clipboard; set by the view, which owns the clipboard.</summary>
    public Func<Task<string?>>? ReadClipboard { get; set; }

    /// <summary>Sets what the startup open opens instead of the last project.</summary>
    public void SetStartupRequest(LaunchRequest? request) => _pending = request;

    /// <summary>
    /// The startup open: the pending request, else the reopen-last preference; then any request
    /// that arrived meanwhile.
    /// </summary>
    public async Task OpenStartupAsync()
    {
        try
        {
            var request = _pending;
            _pending = null;
            if (request == null)
                await _home.TryReopenLastProjectAsync();
            else
                await OpenAsync(request);
            while (_pending is { } next)
            {
                _pending = null;
                await OpenAsync(next);
            }
        }
        finally
        {
            _ready = true;
        }
    }

    /// <summary>
    /// Opens <paramref name="request"/> now, or right after the startup open when that is still to
    /// come. Requests open one after another; a failure is reported, never thrown.
    /// </summary>
    public void Submit(LaunchRequest request)
    {
        if (!_ready)
        {
            _pending = request;
            return;
        }
        _ = OpenReportingFailuresAsync(request);
    }

    /// <summary>Opens <paramref name="request"/> once earlier requests are done; returns whether a design opened.</summary>
    public async Task<bool> OpenAsync(LaunchRequest request)
    {
        await _gate.WaitAsync();
        try
        {
            return request switch
            {
                LaunchRequest.DesignFile file => await _home.OpenStartupProjectAsync(file.Path, asCopy: false),
                LaunchRequest.SharedDesign shared => await OpenSharedAsync(shared.DesignJson),
                LaunchRequest.ClipboardHandoff handoff => await OpenHandoffAsync(handoff.Hash),
                _ => Problem(Translate("Share.Damaged")),
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task OpenReportingFailuresAsync(LaunchRequest request)
    {
        try
        {
            await OpenAsync(request);
        }
        catch (Exception ex)
        {
            // Fire-and-forget from an OS activation: nobody else would ever see this failure.
            Problem(string.Format(CultureInfo.CurrentCulture, Translate("Handoff.Failed"), ex.Message));
        }
    }

    /// <summary>
    /// Reads the clipboard until it holds the handed-over link: the app has just been brought to the
    /// front, and some systems (Wayland) only serve the clipboard to the focused window.
    /// </summary>
    private async Task<bool> OpenHandoffAsync(string hash)
    {
        for (var attempt = 1; ; attempt++)
        {
            var text = ReadClipboard == null ? null : await ReadClipboard();
            if (text != null && await DecodeHandoffAsync(text, hash) is { } decoded)
                return decoded.Json is { } json ? await OpenSharedAsync(json) : Problem(Translate("Share.Damaged"));
            if (attempt == ClipboardAttempts)
                return Problem(Translate("Handoff.ClipboardChanged"));
            await Task.Delay(ClipboardRetryDelay);
        }
    }

    /// <summary>The design of <paramref name="text"/> when its hash matches (off the UI thread: up to 32 MiB).</summary>
    private static Task<HandoffText?> DecodeHandoffAsync(string text, string hash)
    {
        if (text.Length > DesignShareLink.MaxHandedOverDesignBytes)
            return Task.FromResult<HandoffText?>(null);
        HandoffText? Decode()
        {
            var link = text.Trim();
            return DesktopLaunchLink.HashOf(link) == hash ? new HandoffText(DesignShareLink.ReadHandedOverDesign(link)) : null;
        }
        return OperatingSystem.IsBrowser() ? Task.FromResult(Decode()) : Task.Run(Decode);
    }

    private sealed record HandoffText(string? Json);

    private async Task<bool> OpenSharedAsync(string designJson)
    {
        if (SharedDesignFile.TryWrite(designJson, out var error) is not { } path)
            return Problem(string.Format(CultureInfo.CurrentCulture, Translate("Handoff.StoreFailed"), error));
        var opened = await _home.OpenStartupProjectAsync(path, asCopy: true);
        if (opened)
            _reportStatus(Translate("Handoff.Opened"));
        return opened;
    }

    private bool Problem(string message)
    {
        _reportProblem(message);
        _reportStatus(message);
        return false;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
