using System.Globalization;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Components.Core;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// Describes an FDTD result applied to a placed component: how many wavelengths were
/// applied, whether every instance inherits it and which previously defined wavelengths
/// the run did not cover.
/// </summary>
internal static class InstanceFdtdRunReport
{
    /// <summary>
    /// Wavelengths (nm) still in the component's effective S-matrix map that the run did NOT
    /// recompute — they keep their old (typically PDK-default) values, so the user must be told.
    /// </summary>
    public static IReadOnlyList<int> FindStaleWavelengths(Component component, ComponentSMatrixData data) =>
        component.WaveLengthToSMatrixMap.Keys
            .Where(nm => !data.Wavelengths.ContainsKey(nm.ToString(CultureInfo.InvariantCulture)))
            .OrderBy(nm => nm)
            .ToList();

    /// <summary>Lists wavelengths as "1500, 1550 nm".</summary>
    public static string FormatNm(IReadOnlyList<int> wavelengthsNm) =>
        string.Join(", ", wavelengthsNm.Select(nm => nm.ToString(CultureInfo.InvariantCulture))) + " nm";

    /// <summary>Solver status after a successful run: energy check, applied count, scope and stale wavelengths.</summary>
    public static string SolverStatus(
        FdtdSMatrixResult result, ApplyResult? apply, bool propagatedToTemplate, IReadOnlyList<int> staleNm)
    {
        var worst = result.EnergySumPerInput.Count > 0 ? result.EnergySumPerInput.Values.Max() : 0.0;
        var energy = result.EnergySumPerInput.Count > 0
            ? string.Format(Translate("CompSettings.EnergySummary"), worst)
            : "";
        var applied = apply == null
            ? ""
            : string.Format(Translate("CompSettings.AppliedWavelengths"), apply.Applied);
        var scope = propagatedToTemplate ? Translate("CompSettings.AppliedAllInstances") : "";
        var stale = staleNm.Count == 0
            ? ""
            : string.Format(Translate("CompSettings.StaleNotCovered"), FormatNm(staleNm));
        return string.Format(Translate("CompSettings.FdtdDone"),
            result.Wavelengths.Count, energy, applied, scope, stale);
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
