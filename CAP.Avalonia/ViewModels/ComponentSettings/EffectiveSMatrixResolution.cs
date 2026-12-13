using CAP.Avalonia.Services;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>Resolves viewer data with the simulator's override application rules.</summary>
internal sealed record EffectiveSMatrixResolution(
    Dictionary<int, SMatrix> Matrices, HashSet<int> OverriddenWavelengths)
{
    internal static EffectiveSMatrixResolution Resolve(Component? liveComponent,
        Dictionary<int, SMatrix>? matrices, IReadOnlyList<Pin>? pins,
        IReadOnlyList<string>? names, ComponentSMatrixData? overrides)
    {
        var effective = new Dictionary<int, SMatrix>(liveComponent?.WaveLengthToSMatrixMap ?? matrices ?? new());
        var accepted = new Dictionary<int, SMatrix>();
        if (overrides != null && pins != null)
        {
            var physicalPins = liveComponent?.PhysicalPins.Where(p => p.LogicalPin != null).ToList();
            SMatrixOverrideApplicator.ApplyToMatrices(overrides,
                physicalPins?.Select(p => p.LogicalPin!).ToList() ?? pins,
                physicalPins?.Select(p => p.Name).ToList() ?? names ?? pins.Select(p => p.Name).ToList(), accepted);
        }

        // Live matrices have already been resolved by the simulator; only template previews need application.
        if (liveComponent == null)
            foreach (var (wavelength, matrix) in accepted)
                effective[wavelength] = matrix;
        return new(effective, accepted.Keys.Where(effective.ContainsKey).ToHashSet());
    }
}
