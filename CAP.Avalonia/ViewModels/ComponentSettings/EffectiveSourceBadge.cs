using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd.RunPlanning;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// Short chip naming where a component's effective S-matrix comes from: "FDTD 2D" / "FDTD 3D"
/// for solver results, "Imported" for other user data, "PDK default" for the foundry original.
/// </summary>
/// <param name="Text">Chip caption in the UI language.</param>
/// <param name="IsUserData">True when user data (a run or an import) replaced the PDK original.</param>
public sealed record EffectiveSourceBadge(string Text, bool IsUserData)
{
    /// <summary>Classifies the effective source from its stored dimensionality tag and provenance note.</summary>
    public static EffectiveSourceBadge Describe(string? dimensionality, string? provenance)
    {
        if (FdtdDimensionalityTag.Resolve(dimensionality, provenance) is { } tag)
            return new EffectiveSourceBadge("FDTD " + tag, true);
        return string.IsNullOrWhiteSpace(provenance)
            ? new EffectiveSourceBadge(Translate("FdtdWindow.SourcePdk"), false)
            : new EffectiveSourceBadge(Translate("FdtdWindow.SourceImported"), true);
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
