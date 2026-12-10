using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace CAP.Avalonia.Services;

/// <summary>
/// Packs a design into a link that opens it in the web app: the design's JSON, gzip-compressed
/// and base64url-encoded, in the URL fragment (<c>#design=…</c>). Browsers never send the fragment
/// to a server, so the design stays between the people who share the link.
/// </summary>
public static class DesignShareLink
{
    /// <summary>Where the published web app lives; links made on the desktop point here.</summary>
    public const string PublicAppUrl = "https://lunima.org/app/";

    /// <summary>Longer links are refused: many chat tools and mail clients cut them.</summary>
    public const int MaxLinkLength = 64 * 1024;

    /// <summary>
    /// The largest design JSON a link carries (1 MiB). Larger designs are refused before compressing,
    /// and a link that inflates beyond it is treated as damaged.
    /// </summary>
    public const int MaxDesignBytes = MaxLinkLength * MaxCompressionRatio;

    /// <summary>
    /// The largest design a clipboard handoff carries (32 MiB, far above the largest example). Its
    /// hash already ties it to the click that made it, so it is not held to link limits.
    /// </summary>
    public const int MaxHandedOverDesignBytes = 32 * 1024 * 1024;

    /// <summary>Design JSON rarely compresses better than this, so larger designs cannot fit a link.</summary>
    private const int MaxCompressionRatio = 16;
    private const string FragmentPrefix = "#design=";
    private const int Base64Block = 4;
    private const int CopyBufferBytes = 81920;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>A link to <paramref name="appUrl"/> (any fragment removed) carrying the design.</summary>
    /// <param name="appUrl">The web app address the link opens.</param>
    /// <param name="designJson">The design.</param>
    /// <param name="fast">Compress quickly rather than small: for a clipboard handoff, where the length
    /// matters less than the click (a large design must not freeze the single-threaded web app).</param>
    public static string Create(string appUrl, string designJson, bool fast = false)
    {
        var baseUrl = appUrl.Split('#')[0];
        var level = fast ? CompressionLevel.Fastest : CompressionLevel.SmallestSize;
        return baseUrl + FragmentPrefix + ToBase64Url(Compress(Encoding.UTF8.GetBytes(designJson), level));
    }

    /// <summary>
    /// The link for the design, or <c>null</c> when it would be longer than <see cref="MaxLinkLength"/>.
    /// A design over <see cref="MaxDesignBytes"/> is refused without compressing it.
    /// </summary>
    public static string? TryCreate(string appUrl, string designJson)
    {
        if (Encoding.UTF8.GetByteCount(designJson) > MaxDesignBytes)
            return null;
        var link = Create(appUrl, designJson);
        return link.Length > MaxLinkLength ? null : link;
    }

    /// <summary>Whether <paramref name="url"/> is a share link, damaged or not.</summary>
    public static bool CarriesDesign(string url) => url.Contains(FragmentPrefix, StringComparison.Ordinal);

    /// <summary>
    /// The design JSON in <paramref name="url"/>; <c>null</c> without one or when it is damaged. A link
    /// cut short by a chat tool can still inflate to bytes, so only well-formed JSON counts.
    /// </summary>
    public static string? ReadDesign(string url) => ReadDesign(url, MaxLinkLength, MaxDesignBytes);

    /// <summary>
    /// The design of a share link handed over on the clipboard, after its hash matched: like
    /// <see cref="ReadDesign(string)"/>, up to <see cref="MaxHandedOverDesignBytes"/>.
    /// </summary>
    public static string? ReadHandedOverDesign(string url) =>
        ReadDesign(url, MaxHandedOverDesignBytes, MaxHandedOverDesignBytes);

    private static string? ReadDesign(string url, int maxPayloadLength, int maxDesignBytes)
    {
        var start = url.IndexOf(FragmentPrefix, StringComparison.Ordinal);
        if (start < 0)
            return null;
        var payload = url[(start + FragmentPrefix.Length)..].Trim();
        if (payload.Length == 0 || payload.Length > maxPayloadLength)
            return null;
        try
        {
            var json = StrictUtf8.GetString(Decompress(FromBase64Url(payload), maxDesignBytes));
            using var _ = JsonDocument.Parse(json);
            return json;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or ArgumentException or JsonException)
        {
            return null;
        }
    }

    private static byte[] Compress(byte[] data, CompressionLevel level)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, level))
            gzip.Write(data);
        return output.ToArray();
    }

    /// <summary>Stops at <paramref name="maxDesignBytes"/>, so a crafted link cannot exhaust memory.</summary>
    private static byte[] Decompress(byte[] data, int maxDesignBytes)
    {
        using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[CopyBufferBytes];
        int read;
        while ((read = gzip.Read(buffer)) > 0)
        {
            if (output.Length + read > maxDesignBytes)
                throw new InvalidDataException("The shared design is larger than any link carries.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static string ToBase64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var base64 = text.Replace('-', '+').Replace('_', '/');
        var padding = (Base64Block - base64.Length % Base64Block) % Base64Block;
        return Convert.FromBase64String(base64 + new string('=', padding));
    }
}
