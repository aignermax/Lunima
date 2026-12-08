using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.ExternalPorts.LaserSpectrum;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP.Avalonia.Services;

/// <summary>Captures source identity and RIN using the same component scope as the simulation.</summary>
internal static class SimulationNoiseSources
{
    internal static SimulationSourceInput[] Capture(SimulationSourceInput[] sources,
        IReadOnlyList<ComponentViewModel> components, IReadOnlyList<ComponentViewModel> parts)
    {
        var configs = components.Concat(parts).Where(c => c.LaserConfig != null)
            .GroupBy(c => c.Component).ToDictionary(g => g.Key, g => g.Last().LaserConfig!);
        var owners = SimulationService.GetAllComponentsRecursively(components)
            .SelectMany(c => c.PhysicalPins.Where(p => p.LogicalPin != null)
                .Select(p => (Id: p.LogicalPin.IDInFlow, Component: c)))
            .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.Last().Component);
        return sources.Select(source =>
        {
            var owner = owners[source.FlowId];
            return source with { NoiseSourceId = owner.Id.ToString(),
                RinDbPerHz = configs.GetValueOrDefault(owner)?.RinDbPerHz ?? LaserSpectrumModel.DefaultRinDbPerHz };
        }).ToArray();
    }
}
