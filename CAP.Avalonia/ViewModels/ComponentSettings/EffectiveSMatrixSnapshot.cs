using System.Globalization;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>Captures the effective numeric matrices in physical port order for file exchange.</summary>
internal static class EffectiveSMatrixSnapshot
{
    internal static ComponentSMatrixData Capture(Dictionary<int, SMatrix>? matrices, IReadOnlyList<Pin>? pins,
        IReadOnlyList<string>? names, ComponentSMatrixData? overrides, string? source, string? dimensionality)
    {
        var data = new ComponentSMatrixData { SourceNote = source, Dimensionality = dimensionality };
        if (matrices != null && pins != null)
        {
            foreach (var (wavelength, original) in matrices)
            {
                var key = wavelength.ToString(CultureInfo.InvariantCulture);
                if (overrides?.Wavelengths.ContainsKey(key) == true) continue;
                var matrix = original.CreateEvaluatedSnapshot();
                var entry = new SMatrixWavelengthEntry
                {
                    Rows = pins.Count, Cols = pins.Count,
                    PortNames = names?.ToList() ?? pins.Select(p => p.Name).ToList()
                };
                foreach (var output in pins)
                    foreach (var input in pins)
                    {
                        var value = matrix.SMat[matrix.PinReference[output.IDOutFlow], matrix.PinReference[input.IDInFlow]];
                        entry.Real.Add(value.Real);
                        entry.Imag.Add(value.Imaginary);
                    }
                data.Wavelengths[key] = entry;
            }
        }
        if (overrides != null)
            foreach (var (key, entry) in overrides.Wavelengths)
            {
                var copy = entry.Copy();
                copy.PortNames ??= names?.ToList() ?? pins?.Select(p => p.Name).ToList();
                data.Wavelengths[key] = copy;
            }
        return data;
    }
}
