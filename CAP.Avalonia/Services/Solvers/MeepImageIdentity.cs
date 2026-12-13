using System.Security.Cryptography;
using System.Text;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>Content identity of the shipped Meep build recipe and its copied scripts.</summary>
public static class MeepImageIdentity
{
    private const int HashPrefixLength = 16;

    /// <summary>Files copied from the scripts build context, in canonical hash order.</summary>
    public static IReadOnlyList<string> CopiedScripts { get; } = Array.AsReadOnly(new[]
    {
        "fdtd_sparams.py", "fdtd_z_mirror.py", "fdtd_field_capture.py", "fdtd_field_helpers.py",
        "fdtd_setup.py", "fdtd_field_volume.py"
    });

    /// <summary>Computes a checkout-path and line-ending independent Docker tag.</summary>
    public static string ComputeTag(string dockerfilePath, string buildContext)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendFile(hash, dockerfilePath);
        foreach (var script in CopiedScripts)
            AppendFile(hash, Path.Combine(buildContext, script));
        return "lunima-meep:3-" + Convert.ToHexString(hash.GetHashAndReset())[..HashPrefixLength].ToLowerInvariant();
    }

    private static void AppendFile(IncrementalHash hash, string path)
    {
        var text = File.ReadAllText(path).Replace("\r\n", "\n").Replace('\r', '\n');
        // Fixed-size per-file digests preserve file boundaries without platform-specific lengths.
        hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
