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

    /// <summary>Opens <paramref name="request"/> now, or right after the startup open when that is still to come.</summary>
    public Task SubmitAsync(LaunchRequest request)
    {
        if (_ready)
            return OpenAsync(request);
        _pending = request;
        return Task.CompletedTask;
    }

    /// <summary>Opens <paramref name="request"/>; returns whether a design opened.</summary>
    public async Task<bool> OpenAsync(LaunchRequest request) => request switch
    {
        LaunchRequest.DesignFile file => await _home.OpenStartupProjectAsync(file.Path, asCopy: false),
        LaunchRequest.SharedDesign shared => await OpenSharedAsync(shared.DesignJson),
        LaunchRequest.ClipboardHandoff handoff => await OpenHandoffAsync(handoff.Hash),
        _ => Problem(Translate("Share.Damaged")),
    };

    private async Task<bool> OpenHandoffAsync(string hash)
    {
        var text = ReadClipboard == null ? null : await ReadClipboard();
        if (text == null || DesktopLaunchLink.HashOf(text.Trim()) != hash)
            return Problem(Translate("Handoff.ClipboardChanged"));
        return DesignShareLink.ReadHandedOverDesign(text.Trim()) is { } json
            ? await OpenSharedAsync(json)
            : Problem(Translate("Share.Damaged"));
    }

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
