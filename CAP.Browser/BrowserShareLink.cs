using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.ViewModels;

namespace CAP.Browser;

/// <summary>
/// Opens the design a share link carries (<c>#design=…</c>) as an unsaved copy, and makes links
/// created here point back at this page.
/// </summary>
internal static class BrowserShareLink
{
    private const string PageDirectory = "/";

    /// <summary>Configures <paramref name="vm"/> for the page at <paramref name="pageUrl"/>.</summary>
    public static void Apply(MainViewModel vm, string pageUrl)
    {
        vm.ShareLink.AppUrl = BrowserInterop.PageUrl;
        if (DesignShareLink.CarriesDesign(pageUrl))
            vm.Launches.SetStartupRequest(LaunchRequestParser.Parse([pageUrl], PageDirectory));
    }
}
