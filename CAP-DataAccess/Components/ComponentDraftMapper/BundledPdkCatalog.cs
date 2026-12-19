namespace CAP_DataAccess.Components.ComponentDraftMapper;

/// <summary>Bundled PDK discovery and write-boundary policy for one application base directory.</summary>
public sealed class BundledPdkCatalog(string baseDirectory) : IBundledPdkCatalog
{
    /// <summary>
    /// The bundled PDK files in name order. Directory enumeration order is unspecified on Linux
    /// and macOS, and the load order decides which of several value-compatible PDKs supplies
    /// process data such as the metal layer, so it must not depend on the file system.
    /// </summary>
    public BundledPdkInventory? ReadInventory()
    {
        var directory = BundledPdkPaths.ResolveBundledPdkDirectory(baseDirectory);
        return directory is null ? null : new BundledPdkInventory(directory,
            Array.AsReadOnly(PdkFileOrder.Sorted(Directory.GetFiles(directory, "*.json"))));
    }

    public bool IsBundledFile(string filePath) => BundledPdkPaths.IsBundledPdkFile(filePath, baseDirectory);
}
