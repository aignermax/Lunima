using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP_DataAccess.Persistence.NativeDesign;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Sharing;

/// <summary>
/// "Copy share link": puts a link on the clipboard that opens the current design in the web app,
/// without anyone installing Lunima. The design travels inside the link (see
/// <see cref="DesignShareLink"/>); nothing is uploaded.
/// </summary>
public partial class ShareLinkViewModel : ObservableObject
{
    private const double BytesPerKilobyte = 1024;
    private const string KilobyteFormat = "0.#";
    private static readonly JsonSerializerOptions CompactJson = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Func<DesignFileData> _captureDesign;
    private readonly Action<string> _reportStatus;

    /// <summary>Creates the action for the design <paramref name="captureDesign"/> returns.</summary>
    public ShareLinkViewModel(Func<DesignFileData> captureDesign, Action<string> reportStatus)
    {
        _captureDesign = captureDesign;
        _reportStatus = reportStatus;
    }

    /// <summary>The web app address links point to; the web app sets its own page address.</summary>
    public Func<string> AppUrl { get; set; } = () => DesignShareLink.PublicAppUrl;

    /// <summary>Puts text on the clipboard; set by the view, which owns the clipboard.</summary>
    public Func<string, Task>? CopyToClipboard { get; set; }

    /// <summary>The last link copied, for tests and a later "show link" surface.</summary>
    [ObservableProperty]
    private string? _lastLink;

    /// <summary>
    /// Captures the design on the calling (UI) thread, then serializes and compresses it on the
    /// thread pool: a large design takes longer than the UI may freeze. The browser has one thread,
    /// so there the work runs at once: deferring it would only move the clipboard write past the
    /// click, and Safari accepts clipboard writes only while a click is being handled.
    /// </summary>
    [RelayCommand]
    private async Task CopyLinkAsync()
    {
        if (CopyToClipboard is not { } copy)
        {
            _reportStatus(Translate("Share.NoClipboard"));
            return;
        }
        var design = _captureDesign();
        var appUrl = AppUrl();
        var (link, designBytes) = OperatingSystem.IsBrowser()
            ? BuildLink(design, appUrl)
            : await Task.Run(() => BuildLink(design, appUrl));
        if (link == null)
        {
            _reportStatus(Format("Share.TooLarge", Kilobytes(designBytes)));
            return;
        }
        await copy(link);
        LastLink = link;
        _reportStatus(Format("Share.Copied", Kilobytes(link.Length)));
    }

    /// <summary>The design as the compact JSON a link carries (no null members).</summary>
    public static string ToLinkJson(DesignFileData design) => JsonSerializer.Serialize(design, CompactJson);

    private static (string? Link, int DesignBytes) BuildLink(DesignFileData design, string appUrl)
    {
        var json = ToLinkJson(design);
        return (DesignShareLink.TryCreate(appUrl, json), System.Text.Encoding.UTF8.GetByteCount(json));
    }

    private static string Kilobytes(int bytes) =>
        (bytes / BytesPerKilobyte).ToString(KilobyteFormat, CultureInfo.CurrentCulture);

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);

    private static string Format(string key, string value) => string.Format(CultureInfo.CurrentCulture, Translate(key), value);
}
