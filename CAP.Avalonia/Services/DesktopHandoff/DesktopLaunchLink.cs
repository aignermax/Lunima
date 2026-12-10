using System.Security.Cryptography;
using System.Text;

namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>
/// A <c>lunima://</c> link that hands a design from the web app to the installed desktop app.
/// Small designs ride in the link itself (<c>lunima://open#design=…</c>). Browsers on Windows
/// refuse app links over 2,048 characters, so larger designs travel on the clipboard as a share
/// link and the app link carries only the start of its SHA-256 (<c>?handoff=clipboard&amp;sha=…</c>).
/// </summary>
public static class DesktopLaunchLink
{
    /// <summary>The URL scheme the desktop app registers.</summary>
    public const string Scheme = "lunima";

    /// <summary>The address a launch link opens.</summary>
    public const string OpenAddress = Scheme + "://open";

    /// <summary>Longest link that carries the design itself; Chromium on Windows stops at 2,048.</summary>
    public const int MaxDirectLength = 2000;

    private const string HandoffParameter = "handoff";
    private const string ClipboardHandoff = "clipboard";
    private const string HashParameter = "sha";
    private const int HashLength = 16;

    /// <summary>
    /// The launch for <paramref name="shareLink"/>: direct when it fits, otherwise a clipboard
    /// handoff whose <see cref="DesktopLaunch.ClipboardText"/> the caller must put on the clipboard.
    /// </summary>
    public static DesktopLaunch Create(string shareLink)
    {
        var fragment = shareLink.IndexOf('#');
        if (fragment >= 0)
        {
            var direct = OpenAddress + shareLink[fragment..];
            if (direct.Length <= MaxDirectLength)
                return new DesktopLaunch(direct, ClipboardText: null);
        }
        var handoff = $"{OpenAddress}?{HandoffParameter}={ClipboardHandoff}&{HashParameter}={HashOf(shareLink)}";
        return new DesktopLaunch(handoff, shareLink);
    }

    /// <summary>The hash a clipboard handoff carries: the first 16 hex digits of the text's SHA-256.</summary>
    public static string HashOf(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..HashLength].ToLowerInvariant();

    /// <summary>Whether <paramref name="text"/> is a <c>lunima:</c> link.</summary>
    public static bool IsLaunchLink(string text) =>
        text.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase);

    /// <summary>The expected hash of a clipboard handoff link; <c>null</c> for any other link.</summary>
    public static string? ReadHandoffHash(string link)
    {
        var query = link.IndexOf('?');
        if (!IsLaunchLink(link) || query < 0)
            return null;
        var end = link.IndexOf('#', query);
        var parameters = (end < 0 ? link[(query + 1)..] : link[(query + 1)..end]).Split('&');
        var isHandoff = parameters.Contains($"{HandoffParameter}={ClipboardHandoff}", StringComparer.OrdinalIgnoreCase);
        var hash = parameters.FirstOrDefault(p => p.StartsWith(HashParameter + "=", StringComparison.OrdinalIgnoreCase))?[(HashParameter.Length + 1)..];
        return isHandoff && hash is { Length: HashLength } && hash.All(char.IsAsciiHexDigit) ? hash.ToLowerInvariant() : null;
    }
}

/// <summary>An app link to open, and the text that must be on the clipboard first (handoffs only).</summary>
/// <param name="Url">The <c>lunima://</c> link.</param>
/// <param name="ClipboardText">The share link the app reads from the clipboard; <c>null</c> for a direct link.</param>
public sealed record DesktopLaunch(string Url, string? ClipboardText);
