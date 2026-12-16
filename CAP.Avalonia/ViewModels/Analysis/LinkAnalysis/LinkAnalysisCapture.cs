using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Simulation;
using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.Components.Core;
using CAP_Core.Grid;
using CAP_Core.ExternalPorts.LaserSpectrum;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;

/// <summary>
/// Detached link-analysis input read on the document owner's thread: the receivers, the laser
/// datasheets (power, RIN, linewidth from each source's laser settings) and the power-budget
/// capture that itemizes the losses. No editor object leaves this record.
/// </summary>
internal sealed record LinkAnalysisCapture(PowerBudgetInput BudgetInput, IReadOnlyList<LaserDatasheet> Lasers,
    IReadOnlyList<NoiseBudgetReceivers> Receivers)
{
    /// <summary>Captures receivers, sources and the budget input of <paramref name="canvas"/>.</summary>
    internal static LinkAnalysisCapture Capture(DesignCanvasViewModel canvas, SimulationService simulation)
    {
        var receivers = NoiseBudgetReceivers.Capture(canvas, includePassThroughCouplers: false);
        var ports = new PhysicalExternalPortManager();
        simulation.ConfigureLightSources(canvas, ports);
        var sources = ports.GetUsedExternalInputs()
            .Select(input => new SimulationSourceInput(input.AttachedComponentPinId,
                input.Input.LaserType.WaveLengthInNm, input.Input.InFlowField, input.Input.LaserOutputPowerMw))
            .GroupBy(source => source.FlowId).Select(PeakSample)
            .OrderBy(source => source.FlowId).ToArray();
        var detectors = receivers.SelectMany(receiver => receiver.PinIds
            .Select(pin => new PowerBudgetDetector(pin, receiver.ComponentId, receiver.Detector)));
        var components = canvas.Components.Select(vm => vm.Component).ToArray();
        var budget = PowerBudgetCapture.Capture(components, canvas.ConnectionManager.Connections, sources, detectors);
        return new LinkAnalysisCapture(budget, Datasheets(canvas, sources), receivers);
    }

    /// <summary>
    /// One budget source per laser pin: a spectral laser injects several wavelength samples,
    /// so its total power is itemized at the strongest sample's wavelength.
    /// </summary>
    private static SimulationSourceInput PeakSample(IGrouping<Guid, SimulationSourceInput> samples)
    {
        if (samples.Count() == 1) return samples.First();
        var peak = samples.MaxBy(sample => sample.Field.Magnitude);
        double totalRelativePower = samples.Sum(sample => sample.Field.Magnitude * sample.Field.Magnitude);
        return peak with { Field = new Complex(Math.Sqrt(totalRelativePower), 0) };
    }

    private static IReadOnlyList<LaserDatasheet> Datasheets(DesignCanvasViewModel canvas, IEnumerable<SimulationSourceInput> sources)
    {
        var parts = canvas.Surface.IsActive ? canvas.Surface.Items : Array.Empty<ComponentViewModel>();
        var configs = canvas.Components.Concat(parts).Where(vm => vm.LaserConfig != null)
            .GroupBy(vm => vm.Component).ToDictionary(group => group.Key, group => group.Last().LaserConfig!);
        var owners = SimulationService.GetAllComponentsRecursively(canvas.Components)
            .SelectMany(component => component.PhysicalPins.Where(pin => pin.LogicalPin != null)
                .Select(pin => (Id: pin.LogicalPin.IDInFlow, Component: component, Pin: pin)))
            .GroupBy(entry => entry.Id).ToDictionary(group => group.Key, group => group.Last());
        return sources.Select(source =>
        {
            var owner = owners[source.FlowId];
            return Datasheet(owner.Component, owner.Pin.Name, configs.GetValueOrDefault(owner.Component), source);
        }).ToArray();
    }

    private static LaserDatasheet Datasheet(Component owner, string pinName, LaserConfig? config, SimulationSourceInput source)
    {
        double launchMw = source.Field.Magnitude * source.Field.Magnitude * source.LaserOutputPowerMw;
        double linewidthNm = config?.IsSpectralShape == true ? config.LinewidthFwhmNm : 0;
        return LaserDatasheet.FromLinewidthNm(owner.Name + "." + pinName, config?.WavelengthNm ?? source.WavelengthNm,
            launchMw, config?.RinDbPerHz ?? LaserSpectrumModel.DefaultRinDbPerHz, linewidthNm);
    }
}
