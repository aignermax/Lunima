using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.Photodetection;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Detached receiver parameters and flow ids from the recursively simulated component scope.</summary>
internal sealed record NoiseBudgetReceivers(string ComponentId, Guid ComponentInstanceId,
    PhotodetectorDescription Detector, Guid[] PinIds)
{
    internal static NoiseBudgetReceivers[] Capture(DesignCanvasViewModel canvas)
    {
        var components = SimulationService.GetAllComponentsRecursively(canvas.Components);
        var wiredFlowIds = canvas.ConnectionManager.Connections.SelectMany(c => new[] { c.StartPin, c.EndPin })
            .Concat(components.OfType<ComponentGroup>().SelectMany(g => g.InternalPaths)
                .SelectMany(p => new[] { p.StartPin, p.EndPin }))
            .Where(p => p?.LogicalPin != null).Select(p => p!.LogicalPin.IDInFlow).ToHashSet();
        return components.Where(c => c is not ComponentGroup).Select(c =>
        {
            var pins = c.PhysicalPins.Where(p => p.LogicalPin?.MatterType == MatterType.Light).ToArray();
            var source = SimulationService.IsLightSource(c);
            var receiver = source ? !c.LaserEnabled
                : pins.Length == 1 && wiredFlowIds.Contains(pins[0].LogicalPin.IDInFlow);
            return receiver ? new NoiseBudgetReceivers(c.Identifier, c.Id, c.Photodetector ?? PhotodetectorResolver.Generic,
                pins.Select(p => p.LogicalPin.IDInFlow).ToArray()) : null;
        }).OfType<NoiseBudgetReceivers>().ToArray();
    }

    internal double EffectiveRinDbPerHz(SimulationResult result, double watts)
    {
        if (watts <= 0) return double.NegativeInfinity;
        var powerMw = watts * 1000;
        var relativeVariance = result.SourceIntensityResponses.Sum(source =>
        {
            var response = PinIds.Sum(id => source.ResponseMilliwatts.GetValueOrDefault(id)) / powerMw;
            return Math.Pow(10, source.RinDbPerHz / 10) * response * response;
        });
        return 10 * Math.Log10(relativeVariance);
    }
}
