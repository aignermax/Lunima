using System.Runtime.InteropServices.JavaScript;

namespace CAP.Browser;

/// <summary>The page functions in <c>wwwroot/lunima-host.js</c>.</summary>
internal static partial class BrowserInterop
{
    private const string ModuleName = "lunima-host";

    /// <summary>Loads the module; call once before any other member.</summary>
    public static Task LoadAsync() => JSHost.ImportAsync(ModuleName, "../lunima-host.js");

    /// <summary>Offers <paramref name="content"/> as a download named <paramref name="fileName"/>.</summary>
    public static void DownloadFile(string fileName, string mimeType, byte[] content) =>
        DownloadFileCore(fileName, mimeType, new ArraySegment<byte>(content));

    [JSImport("downloadFile", ModuleName)]
    private static partial void DownloadFileCore(string fileName, string mimeType,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> content);

    /// <summary>Opens <paramref name="url"/> in a new browser tab.</summary>
    [JSImport("openUrl", ModuleName)]
    public static partial void OpenUrl(string url);

    /// <summary>The page's full address, fragment included.</summary>
    [JSImport("pageUrl", ModuleName)]
    public static partial string PageUrl();

    /// <summary>The page's base address.</summary>
    [JSImport("baseUrl", ModuleName)]
    public static partial string BaseUrl();

    /// <summary>A value from the browser's local storage, or <c>null</c>.</summary>
    [JSImport("loadSetting", ModuleName)]
    public static partial string? LoadSetting(string key);

    /// <summary>Stores a value in the browser's local storage.</summary>
    [JSImport("saveSetting", ModuleName)]
    public static partial void SaveSetting(string key, string value);

    /// <summary>The visitor's operating system: <c>windows</c>, <c>macos</c>, <c>linux</c> or <c>other</c>.</summary>
    [JSImport("clientPlatform", ModuleName)]
    public static partial string ClientPlatform();

    /// <summary>
    /// Writes <paramref name="clipboardText"/> (when not null), then opens <paramref name="url"/> with the
    /// system; <paramref name="onOutcome"/> gets <c>opened</c>, <c>not-detected</c> or <c>clipboard-failed</c>.
    /// </summary>
    [JSImport("launchExternal", ModuleName)]
    public static partial void LaunchExternal(string url, string? clipboardText,
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> onOutcome);

    /// <summary>Calls <paramref name="callback"/> when the page is hidden, reloaded or closed.</summary>
    [JSImport("onPageHide", ModuleName)]
    public static partial void OnPageHide([JSMarshalAs<JSType.Function>] Action callback);
}
