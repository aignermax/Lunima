using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.ViewModels;
using CAP_Core.Update;

namespace CAP.Browser;

/// <summary>
/// Opens the design a share link carries (<c>#design=…</c>) as an unsaved copy, makes links
/// created here point back at this page, and connects "Open in Lunima Desktop".
/// </summary>
internal static class BrowserShareLink
{
    private const string PageDirectory = "/";

    /// <summary>Configures <paramref name="vm"/> for the page at <paramref name="pageUrl"/>.</summary>
    /// <param name="vm">The editor.</param>
    /// <param name="pageUrl">The page address, fragment included.</param>
    /// <param name="releases">Finds the desktop installer when the app does not answer.</param>
    public static void Apply(MainViewModel vm, string pageUrl, IReleaseCatalog releases)
    {
        vm.ShareLink.AppUrl = BrowserInterop.PageUrl;
        vm.OpenInDesktop.Connect(new BrowserDesktopLauncher(), releases);
        if (!DesignShareLink.CarriesDesign(pageUrl))
            return;
        vm.Launches.SetStartupRequest(LaunchRequestParser.Parse([pageUrl], PageDirectory));
        vm.OpenInDesktop.OfferForSharedDesign();
    }
}
