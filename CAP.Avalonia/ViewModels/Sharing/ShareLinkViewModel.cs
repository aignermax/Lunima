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

    [RelayCommand]
    private async Task CopyLinkAsync()
    {
        var link = DesignShareLink.Create(AppUrl(), JsonSerializer.Serialize(_captureDesign(), CompactJson));
        var kilobytes = (link.Length / BytesPerKilobyte).ToString("0.#", CultureInfo.CurrentCulture);
        if (link.Length > DesignShareLink.MaxLinkLength)
        {
            _reportStatus(Format("Share.TooLarge", kilobytes));
            return;
        }
        if (CopyToClipboard == null)
        {
            _reportStatus(Translate("Share.NoClipboard"));
            return;
        }
        await CopyToClipboard(link);
        LastLink = link;
        _reportStatus(Format("Share.Copied", kilobytes));
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);

    private static string Format(string key, string value) => string.Format(CultureInfo.CurrentCulture, Translate(key), value);
}
