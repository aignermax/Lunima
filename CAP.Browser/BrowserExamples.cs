using System.IO.Compression;

namespace CAP.Browser;

/// <summary>
/// Fetches the example designs published next to the app (gzip-compressed, see
/// <c>CompressWebExamples</c> in the project file) into the in-memory file system, smallest first,
/// where the shared example catalog finds them exactly as on the desktop.
/// </summary>
internal sealed class BrowserExamples(HttpClient http, string targetDirectory)
{
    private const string RemoteFolder = "examples/";
    private const string IndexFile = "index.txt";
    private const string CompressedSuffix = ".gz";
    private const string PartialSuffix = ".part";
    private const byte GzipMagic1 = 0x1f;
    private const byte GzipMagic2 = 0x8b;
    private const byte JsonObjectStart = (byte)'{';

    /// <summary>Downloads every listed example; returns how many arrived.</summary>
    public async Task<int> FetchAllAsync()
    {
        var names = await ReadIndexAsync();
        Directory.CreateDirectory(targetDirectory);
        var fetched = 0;
        foreach (var name in names)
        {
            try
            {
                await FetchAsync(name);
                fetched++;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
                                           or OperationCanceledException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"[Lunima] Error: example {name} could not be loaded: {ex.Message}");
            }
        }
        return fetched;
    }

    private async Task<IReadOnlyList<string>> ReadIndexAsync()
    {
        var index = await http.GetStringAsync(RemoteFolder + IndexFile);
        return index.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(name => name == Path.GetFileName(name))
            .ToList();
    }

    /// <summary>
    /// Writes the file under a temporary name first, so the catalog never lists a half-written
    /// design.
    /// </summary>
    private async Task FetchAsync(string name)
    {
        var bytes = await http.GetByteArrayAsync(RemoteFolder + Uri.EscapeDataString(name + CompressedSuffix));
        var path = Path.Combine(targetDirectory, name);
        var design = Decompress(bytes);
        if (!LooksLikeJson(design))
            throw new InvalidDataException("the server answered with something other than a design");
        await File.WriteAllBytesAsync(path + PartialSuffix, design);
        File.Move(path + PartialSuffix, path, overwrite: true);
    }

    /// <summary>
    /// Keeps a host's fallback page (HTML for a missing file) out of the catalog; the catalog itself
    /// parses the design.
    /// </summary>
    private static bool LooksLikeJson(byte[] content)
    {
        var text = content.AsSpan();
        if (text.StartsWith(System.Text.Encoding.UTF8.Preamble))
            text = text[System.Text.Encoding.UTF8.Preamble.Length..];
        var start = text.IndexOfAnyExcept(" \t\r\n"u8);
        return start >= 0 && text[start] == JsonObjectStart;
    }

    /// <summary>A host that already decoded the gzip (Content-Encoding) hands over the plain file.</summary>
    private static byte[] Decompress(byte[] bytes)
    {
        if (bytes.Length < 2 || bytes[0] != GzipMagic1 || bytes[1] != GzipMagic2)
            return bytes;
        using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var plain = new MemoryStream();
        gzip.CopyTo(plain);
        return plain.ToArray();
    }
}
