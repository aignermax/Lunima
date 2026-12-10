namespace CAP_Core.Update;

/// <summary>
/// Resolves the running application's semantic version from its assembly metadata.
/// A preview build is published with <c>-p:Version=X.Y.Z-dev.N</c>: its numeric assembly version
/// is only <c>X.Y.Z.0</c>, so the pre-release label lives in the informational version alone.
/// </summary>
public static class InstalledVersion
{
    /// <summary>Version reported when the assembly carries no version at all.</summary>
    public static readonly SemanticVersion Unknown = new(0, 1, 0);

    /// <summary>
    /// Returns the informational version when it describes the same release as the numeric
    /// assembly version (so a host such as the test runner with an unrelated informational
    /// string falls back to the numeric version), otherwise the numeric version.
    /// </summary>
    public static SemanticVersion Resolve(string? informationalVersion, Version? assemblyVersion)
    {
        if (assemblyVersion == null)
            return SemanticVersion.TryParse(informationalVersion, out var only) ? only! : Unknown;

        var numeric = new SemanticVersion(assemblyVersion.Major, assemblyVersion.Minor,
            Math.Max(assemblyVersion.Build, 0));
        if (!SemanticVersion.TryParse(informationalVersion, out var informational))
            return numeric;
        var sameRelease = informational!.Major == numeric.Major && informational.Minor == numeric.Minor
            && informational.Patch == numeric.Patch;
        return sameRelease ? informational : numeric;
    }
}
