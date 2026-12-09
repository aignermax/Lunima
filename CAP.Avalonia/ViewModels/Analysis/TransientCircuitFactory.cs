using System.Numerics;
using CAP_Core.Components;
using CAP_Core.Components.Core;
using CAP_Core.Components.ComponentHelpers;
using CAP_Core.ExternalPorts;
using CAP_Core.ExternalPorts.LaserSpectrum;
using CAP_Core.Grid;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.TimeDomainSimulation;
using CAP_Core.LightCalculation.TimeDomainSimulation.PhaseNoise;
using CAP.Avalonia.ViewModels.Canvas;

using CAP.Avalonia.Services;

namespace CAP.Avalonia.ViewModels.Analysis;

/// <summary>
/// Builds a <see cref="TimeDomainSimulator"/> plus the external light-source
/// ports for the current canvas. Shared by the transient panel (#527) and the
/// eye-diagram panel (#535) so both drive the identical circuit setup.
/// </summary>
internal static class TransientCircuitFactory
{
    /// <summary>Reads editor state once, before a worker is admitted.</summary>
    internal static (TransientCircuitSnapshot Circuit, TransientExcitationSnapshot Excitation) Capture(
        DesignCanvasViewModel canvas)
    {
        var tiles = new ComponentListTileManager();
        foreach (var component in canvas.Components) tiles.AddComponent(component.Component);
        var ports = new PhysicalExternalPortManager();
        ConfigureLightSources(canvas, ports);
        var grid = GridManager.CreateForSimulation(tiles, canvas.ConnectionManager, ports);
        var powers = canvas.Components.Where(c => c.IsLightSource && !c.IsLaserOff)
            .SelectMany(c => c.Component.PhysicalPins.Where(p => p.LogicalPin != null)
                .Select(p => (p.LogicalPin.IDInFlow, c.Component.LaserOutputPowerMw,
                    Rin: c.LaserConfig?.RinDbPerHz ?? LaserSpectrumModel.DefaultRinDbPerHz, c.Component.Id)))
            .ToDictionary(p => p.IDInFlow);
        var excitation = new TransientExcitationSnapshot(ports.GetUsedExternalInputs().Select(input =>
                new TransientSource(input.AttachedComponentPinId, Math.Sqrt(input.Input.InFlowPower.Magnitude),
                    powers[input.AttachedComponentPinId].LaserOutputPowerMw,
                    powers[input.AttachedComponentPinId].Rin, powers[input.AttachedComponentPinId].Id)),
            BuildPhaseNoiseSettings(canvas), CollectOutputCouplerPinIds(canvas), LaserSpectrumModel.DefaultRinDbPerHz);
        return (TransientCircuitSnapshot.Capture(grid, BuildClosureContext(canvas)), excitation);
    }

    /// <summary>
    /// Creates the simulator and the port manager holding all configured light sources.
    /// Every non-directional coupler with its laser switched on is treated as a laser
    /// input; couplers with the laser off are listen-only outputs (#690).
    /// </summary>
    /// <param name="canvas">Canvas providing components and connections.</param>
    /// <param name="onPassivityWarning">
    /// Receives at most ONE warning per component per created simulator when a shipped
    /// measured dataset exceeds passivity within the tolerated noise band (the closure
    /// sweeps many wavelengths — without deduplication the console would repeat the
    /// same component hundreds of times).
    /// </param>
    /// <param name="decorateBuilder">
    /// Optional system-matrix decorator; the Monte-Carlo run passes the fabrication
    /// perturbation here so the transient simulation sees the current
    /// variance sample.
    /// </param>
    public static (TimeDomainSimulator Simulator, PhysicalExternalPortManager Ports) Create(
        DesignCanvasViewModel canvas, Action<PassivityWarning>? onPassivityWarning = null,
        Func<ISystemMatrixBuilder, ISystemMatrixBuilder>? decorateBuilder = null)
    {
        var tileManager = new ComponentListTileManager();
        foreach (var compVm in canvas.Components)
            tileManager.AddComponent(compVm.Component);

        var portManager = new PhysicalExternalPortManager();
        ConfigureLightSources(canvas, portManager);

        var gridManager = GridManager.CreateForSimulation(
            tileManager, canvas.ConnectionManager, portManager);

        ISystemMatrixBuilder builder = new SystemMatrixBuilder(gridManager);
        if (decorateBuilder != null)
            builder = decorateBuilder(builder);
        var context = BuildClosureContext(canvas) with
        {
            PassivityWarningSink = DedupePerComponent(onPassivityWarning),
        };
        return (new TimeDomainSimulator(builder, context), portManager);
    }

    /// <summary>Forwards only the FIRST warning per component name to <paramref name="sink"/>.</summary>
    internal static Action<PassivityWarning>? DedupePerComponent(Action<PassivityWarning>? sink)
    {
        if (sink == null)
            return null;
        var warnedComponents = new HashSet<string>();
        return warning =>
        {
            if (warnedComponents.Add(warning.ComponentName))
                sink(warning);
        };
    }

    /// <summary>
    /// Circuit knowledge for the multi-hop closure solve (field round 4, final batch):
    /// pin owner names let a failure name the non-passive component or the feedback
    /// loop; the coupler light pins are the circuit's external ports, so the |H| ≤ 1
    /// energy guard applies there and NOT to pins inside a ring (cavity buildup is
    /// legitimate physics).
    /// </summary>
    /// <param name="canvas">Canvas providing components.</param>
    internal static TransitiveClosureContext BuildClosureContext(DesignCanvasViewModel canvas)
    {
        var owners = new Dictionary<Guid, string>();
        var ownerInstances = new Dictionary<Guid, Guid>();
        var declaredGain = new Dictionary<Guid, double>();
        var inFlows = new HashSet<Guid>();
        var couplerPinIds = new HashSet<Guid>();
        foreach (var compVm in canvas.Components)
        {
            bool isCoupler = compVm.IsLightSource;
            DeclaredGainCollector.Add(compVm.Component, declaredGain);
            foreach (var pin in compVm.Component.PhysicalPins)
            {
                if (pin.LogicalPin == null) continue;
                owners[pin.LogicalPin.IDInFlow] = compVm.Name;
                owners[pin.LogicalPin.IDOutFlow] = compVm.Name;
                ownerInstances[pin.LogicalPin.IDInFlow] = compVm.Component.Id;
                ownerInstances[pin.LogicalPin.IDOutFlow] = compVm.Component.Id;
                inFlows.Add(pin.LogicalPin.IDInFlow);
                if (isCoupler && pin.LogicalPin.MatterType == MatterType.Light)
                {
                    couplerPinIds.Add(pin.LogicalPin.IDInFlow);
                    couplerPinIds.Add(pin.LogicalPin.IDOutFlow);
                }
            }
        }
        return new TransitiveClosureContext
        {
            PinOwnerNames = owners,
            PinOwnerInstanceIds = ownerInstances,
            DeclaredFieldGainByInstance = declaredGain.Count > 0 ? declaredGain : null,
            InFlowPinIds = declaredGain.Count > 0 ? inFlows : null,
            ExternallyObservablePinIds = couplerPinIds.Count > 0 ? couplerPinIds : null,
        };
    }

    /// <summary>
    /// Collects the light-pin flow ids of every coupler whose laser is switched OFF
    /// (#690). These pins are the design's true outputs: they listen without emitting.
    /// Both flow directions are included so the set matches trace keys regardless of
    /// which flow id the simulator keys a trace by.
    /// </summary>
    /// <param name="canvas">Canvas providing components.</param>
    public static HashSet<Guid> CollectOutputCouplerPinIds(DesignCanvasViewModel canvas)
    {
        var pinIds = new HashSet<Guid>();
        foreach (var compVm in canvas.Components)
        {
            if (!compVm.IsLaserOff) continue;
            foreach (var pin in compVm.Component.PhysicalPins)
            {
                if (pin.LogicalPin?.MatterType != MatterType.Light) continue;
                pinIds.Add(pin.LogicalPin.IDInFlow);
                pinIds.Add(pin.LogicalPin.IDOutFlow);
            }
        }
        return pinIds;
    }

    /// <summary>
    /// Returns the largest enabled-source RIN for legacy callers without per-source data.
    /// Receiver calculations require the contributing source responses, not this canvas summary.
    /// </summary>
    /// <param name="canvas">Canvas providing components.</param>
    public static double ResolveRinDbPerHz(DesignCanvasViewModel canvas)
    {
        double? worst = null;
        foreach (var compVm in canvas.Components)
        {
            if (!compVm.IsLightSource) continue;
            if (compVm.IsLaserOff) continue;
            double rin = compVm.LaserConfig?.RinDbPerHz ?? LaserSpectrumModel.DefaultRinDbPerHz;
            worst = worst == null ? rin : Math.Max(worst.Value, rin);
        }
        return worst ?? LaserSpectrumModel.DefaultRinDbPerHz;
    }

    /// <summary>
    /// Builds the laser phase-noise settings for the transient engine (issue #834):
    /// every enabled coupler with a non-ideal line shape contributes a Wiener phase
    /// walk with Δν = c·Δλ/λ² derived from its configured FWHM linewidth. All light
    /// pins of one coupler share the same laser, hence the same lock group (their
    /// common-mode phase cancels in balanced paths); distinct couplers random-walk
    /// independently. Ideal sources yield zero linewidth — behaviour is unchanged.
    /// </summary>
    /// <param name="canvas">Canvas providing components.</param>
    public static PhaseNoiseSettings BuildPhaseNoiseSettings(DesignCanvasViewModel canvas)
    {
        var settings = new PhaseNoiseSettings();
        int laserIndex = 0;
        foreach (var compVm in canvas.Components)
        {
            if (!compVm.IsLightSource) continue;
            if (compVm.IsLaserOff) continue;

            var config = compVm.LaserConfig;
            double linewidthHz = config is { IsSpectralShape: true }
                ? PhaseNoiseSettings.LinewidthFwhmNmToHz(config.LinewidthFwhmNm, config.WavelengthNm)
                : 0;
            // Component names are not instance-unique; the running index is, and it is
            // deterministic for a given canvas, keeping runs reproducible.
            string lockGroup = $"{compVm.Component.Identifier}_{laserIndex++}";

            foreach (var pin in compVm.Component.PhysicalPins)
            {
                if (pin.LogicalPin?.MatterType != MatterType.Light) continue;
                settings.AddSource(pin.LogicalPin.IDInFlow, new PhaseNoiseSource(linewidthHz, lockGroup));
            }
        }
        return settings;
    }

    /// <summary>
    /// Registers a light source on every light pin of each input coupler.
    /// Couplers whose laser is switched off (#690) are skipped — they act as outputs.
    /// </summary>
    private static void ConfigureLightSources(
        DesignCanvasViewModel canvas, PhysicalExternalPortManager portManager)
    {
        foreach (var compVm in canvas.Components)
        {
            if (!compVm.IsLightSource) continue;
            if (compVm.IsLaserOff) continue;

            var laserConfig = compVm.LaserConfig;
            double power = laserConfig?.InputPower ?? 1.0;
            var laserType = SimulationService.GetLaserTypeForWavelength(
                laserConfig?.WavelengthNm ?? StandardWaveLengths.RedNM);

            foreach (var pin in compVm.Component.PhysicalPins)
            {
                if (pin.LogicalPin?.MatterType != MatterType.Light) continue;
                var input = new ExternalInput(
                    $"src_{compVm.Component.Identifier}_{pin.Name}",
                    laserType, 0, new Complex(power, 0));
                portManager.AddLightSource(input, pin.LogicalPin.IDInFlow);
            }
        }
    }
}
