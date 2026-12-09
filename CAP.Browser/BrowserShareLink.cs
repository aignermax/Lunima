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
    private const string SharedFolder = "lunima-shared";

    /// <summary>Configures <paramref name="vm"/> for the page at <paramref name="pageUrl"/>.</summary>
    public static void Apply(MainViewModel vm, string pageUrl, Action<string> reportProblem)
    {
        vm.ShareLink.AppUrl = BrowserInterop.PageUrl;
        if (!DesignShareLink.CarriesDesign(pageUrl))
            return;
        if (DesignShareLink.ReadDesign(pageUrl) is not { } json || WriteSharedDesign(json) is not { } path)
        {
            reportProblem(LocalizationService.Instance.Translate("Share.Damaged"));
            return;
        }
        vm.StartupDesignFile = path;
        vm.StartupDesignIsCopy = true;
    }

    /// <summary>The design written where the editor opens files from; <c>null</c> when that fails.</summary>
    private static string? WriteSharedDesign(string json)
    {
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), SharedFolder);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, SharedDesignName);
            File.WriteAllText(path, json);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[Lunima] Error: the shared design could not be stored: {ex.Message}");
            return null;
        }
    }
}
