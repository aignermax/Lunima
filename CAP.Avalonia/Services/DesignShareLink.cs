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

    private const string FragmentPrefix = "#design=";
    private const int MaxDesignBytes = 64 * 1024 * 1024;
    private const int Base64Block = 4;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>A link to <paramref name="appUrl"/> (any fragment removed) carrying the design.</summary>
    public static string Create(string appUrl, string designJson)
    {
        var baseUrl = appUrl.Split('#')[0];
        return baseUrl + FragmentPrefix + ToBase64Url(Compress(Encoding.UTF8.GetBytes(designJson)));
    }

    /// <summary>
    /// The design JSON in <paramref name="url"/>; <c>null</c> without one or when it is damaged. A link
    /// cut short by a chat tool can still inflate to bytes, so only well-formed JSON counts.
    /// </summary>
    public static string? ReadDesign(string url)
    {
        var start = url.IndexOf(FragmentPrefix, StringComparison.Ordinal);
        if (start < 0)
            return null;
        var payload = url[(start + FragmentPrefix.Length)..].Trim();
        if (payload.Length == 0)
            return null;
        try
        {
            var json = StrictUtf8.GetString(Decompress(FromBase64Url(payload)));
            using var _ = JsonDocument.Parse(json);
            return json;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or ArgumentException or JsonException)
        {
            return null;
        }
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize))
            gzip.Write(data);
        return output.ToArray();
    }

    /// <summary>Stops at <see cref="MaxDesignBytes"/>, so a crafted link cannot exhaust memory.</summary>
    private static byte[] Decompress(byte[] data)
    {
        using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = gzip.Read(buffer)) > 0)
        {
            if (output.Length + read > MaxDesignBytes)
                throw new InvalidDataException("The shared design is larger than any design Lunima writes.");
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
