using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;

namespace CAP.Browser;

/// <summary>
/// Opens the design a share link carries (<c>#design=…</c>) as an unsaved copy, and makes links
/// created here point back at this page.
/// </summary>
internal static class BrowserShareLink
{
    private const string SharedDesignName = "Shared design.lun";

    /// <summary>Configures <paramref name="vm"/> for the page at <paramref name="pageUrl"/>.</summary>
    public static void Apply(MainViewModel vm, string pageUrl, Action<string> reportProblem)
    {
        vm.ShareLink.AppUrl = BrowserInterop.PageUrl;
        if (!pageUrl.Contains("#design=", StringComparison.Ordinal))
            return;
        if (DesignShareLink.ReadDesign(pageUrl) is not { } json)
        {
            reportProblem(LocalizationService.Instance.Translate("Share.Damaged"));
            return;
        }
        var folder = Path.Combine(Path.GetTempPath(), "lunima-shared");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, SharedDesignName);
        File.WriteAllText(path, json);
        vm.StartupDesignFile = path;
        vm.StartupDesignIsCopy = true;
    }
}
