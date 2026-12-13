using System;
using System.Collections.Generic;
using CAP_Core.Components.Process;

namespace CAP.Avalonia.ViewModels.Process.CutAway;

/// <summary>The values that decide which process a PDK belongs to.</summary>
/// <param name="CoreMaterial">Material with the role "core".</param>
/// <param name="CoreThicknessNm">Core thickness.</param>
/// <param name="CladdingMaterial">Material with the role "cladding".</param>
public sealed record ProcessIdentity(string? CoreMaterial, double? CoreThicknessNm, string? CladdingMaterial);

/// <summary>
/// Tells whether edits made a different process out of the loaded one, by the same rules the
/// process lock uses (<see cref="ProcessCompatibility"/>): core and cladding materials must match
/// and the core thickness must stay within its tolerance. Designs are never rebound silently; the
/// editor shows this before saving.
/// </summary>
public static class ProcessIdentityCheck
{
    /// <summary>Returns the identity values that changed beyond tolerance; empty when it is the same process.</summary>
    public static IReadOnlyList<string> ChangedValues(ProcessIdentity loaded, ProcessIdentity current)
    {
        var changed = new List<string>();
        if (!SameMaterial(loaded.CoreMaterial, current.CoreMaterial))
            changed.Add(nameof(ProcessIdentity.CoreMaterial));
        if (!SameThickness(loaded.CoreThicknessNm, current.CoreThicknessNm))
            changed.Add(nameof(ProcessIdentity.CoreThicknessNm));
        if (!SameMaterial(loaded.CladdingMaterial, current.CladdingMaterial))
            changed.Add(nameof(ProcessIdentity.CladdingMaterial));
        return changed;
    }

    private static bool SameMaterial(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool SameThickness(double? a, double? b) =>
        a == null || b == null
            ? a == b
            : Math.Abs(a.Value - b.Value) <= ProcessCompatibility.CoreThicknessToleranceNm;
}
