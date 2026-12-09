using System.Reflection;

namespace CAP.Browser;

/// <summary>
/// Puts the bundled PDKs where the shared loader looks for them. The desktop ships them as files
/// next to the executable; the browser app carries them as embedded resources and writes them into
/// the in-memory file system before the app starts.
/// </summary>
internal static class BundledPdkInstaller
{
    private const string ResourcePrefix = "PDKs/";

    /// <summary>Writes every embedded PDK to <c>PDKs/</c> under <paramref name="baseDirectory"/>.</summary>
    /// <returns>The number of PDK files written.</returns>
    public static int Install(string baseDirectory)
    {
        var assembly = typeof(BundledPdkInstaller).Assembly;
        var target = Path.Combine(baseDirectory, "PDKs");
        Directory.CreateDirectory(target);
        var count = 0;
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                continue;
            using var source = assembly.GetManifestResourceStream(name)!;
            using var file = File.Create(Path.Combine(target, name[ResourcePrefix.Length..]));
            source.CopyTo(file);
            count++;
        }
        return count;
    }
}
