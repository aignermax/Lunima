using System.Numerics;
using CAP.Avalonia.Services.AgentBridge.Tools.Author;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>
/// Turns a <see cref="SimulationResult"/> into the structured answer an agent needs: what
/// went in (enabled light sources), what came out (every output coupler — a light source with
/// its laser off — and every wired sink such as a photodetector, with received power), where light escapes through unterminated pins, and
/// optionally the power on every wire. <c>power</c> is normalized (linear relative to a unit laser
/// power) and <c>power_db</c> is in dB of that; output <c>powerMw</c>/<c>powerDbm</c> are absolute, each
/// source scaled by its laser output power in mW; <c>transmission_db</c> is relative to the total
/// injected power.
/// </summary>
public static class SimulationReport
{
    /// <summary>Power below this (−80 dB) is reported as dark.</summary>
    public const double DarkPower = 1e-8;

    private const int Decimals = 4;

    private const int PowerDecimals = 8;

    /// <summary>Builds the report for <paramref name="result"/> on <paramref name="canvas"/>.</summary>
    public static object Build(DesignCanvasViewModel canvas, SimulationResult result, bool includeConnections)
    {
        var fields = result.FieldResults ?? new Dictionary<Guid, Complex>();
        var absolute = result.AbsoluteFieldsSqrtMw;
        var sources = canvas.Components
            .Where(c => c.IsLightSource && !c.IsLaserOff)
            .Select(c => new
            {
                Component = c.Component.Identifier,
                c.LaserConfig!.WavelengthNm,
                Power = c.LaserConfig.InputPower,
                LaserPowerMw = c.LaserConfig.OutputPowerMw,
                PowerMw = c.LaserConfig.EmittedPowerMw,
                PowerDbm = Dbm(c.LaserConfig.EmittedPowerMw),
            })
            .ToList();
        var injected = sources.Sum(s => s.Power);

        return new
        {
            result.Success,
            Error = result.ErrorMessage,
            WavelengthsNm = result.WavelengthsUsed,
            Sources = sources,
            InjectedPower = injected,
            InjectedPowerMw = sources.Sum(s => s.PowerMw),
            Outputs = DescribeOutputs(canvas, fields, absolute, injected),
            OpenEnds = DescribeOpenEnds(canvas, fields, absolute),
            Connections = includeConnections ? DescribeWires(canvas) : null,
        };
    }

    /// <summary>
    /// Received power of every output — output couplers (laser off) and wired sinks such as
    /// photodetectors — keyed <c>component</c>.
    /// </summary>
    public static IReadOnlyList<OutputPower> MeasureOutputs(DesignCanvasViewModel canvas, IReadOnlyDictionary<Guid, Complex> fields) =>
        OutputComponents(canvas)
            .Select(c => new OutputPower(c.Component.Identifier, LightPins(c.Component)
                .Sum(p => Power(fields, p.LogicalPin.IDInFlow)), c.Name))
            .ToList();

    /// <summary>
    /// Output couplers with their laser off, plus sinks: non-source components whose only optical
    /// pin is wired, so whatever arrives there ends the light path (detectors, terminators).
    /// </summary>
    public static IEnumerable<ComponentViewModel> OutputComponents(DesignCanvasViewModel canvas)
    {
        var wired = WiredPins(canvas);
        return canvas.Components.Where(c => c.IsLaserOff || IsSink(c, wired));
    }

    private static bool IsSink(ComponentViewModel component, HashSet<PhysicalPin> wired)
    {
        if (component.IsLightSource)
            return false;
        var pins = LightPins(component.Component).Take(2).ToList();
        return pins.Count == 1 && wired.Contains(pins[0]);
    }

    private static HashSet<PhysicalPin> WiredPins(DesignCanvasViewModel canvas) =>
        canvas.Connections
            .SelectMany(c => new[] { c.Connection.StartPin, c.Connection.EndPin })
            .ToHashSet();

    private static IReadOnlyList<object> DescribeOutputs(DesignCanvasViewModel canvas,
        IReadOnlyDictionary<Guid, Complex> fields, IReadOnlyDictionary<Guid, Complex>? absolute, double injected) =>
        OutputComponents(canvas).Select(c =>
        {
            var received = LightPins(c.Component).Sum(p => Power(fields, p.LogicalPin.IDInFlow));
            var receivedMw = AbsoluteMw(absolute, LightPins(c.Component).Select(p => p.LogicalPin.IDInFlow));
            var phase = LightPins(c.Component)
                .Select(p => fields.TryGetValue(p.LogicalPin.IDInFlow, out var a) ? a : Complex.Zero)
                .OrderByDescending(a => a.Magnitude)
                .FirstOrDefault();
            return (object)new AbsoluteOutputReport(
                c.Component.Identifier, c.Name, c.IsLaserOff ? "coupler" : "sink",
                Math.Round(received, PowerDecimals), Db(received), receivedMw, Dbm(receivedMw),
                injected > 0 ? Db(received / injected) : null,
                received > DarkPower ? Math.Round(phase.Phase, Decimals) : null);
        }).ToList();

    /// <summary>Unwired optical pins where light leaves the circuit unused (lost power).</summary>
    private static IReadOnlyList<object> DescribeOpenEnds(DesignCanvasViewModel canvas,
        IReadOnlyDictionary<Guid, Complex> fields, IReadOnlyDictionary<Guid, Complex>? absolute)
    {
        var wired = WiredPins(canvas);
        return canvas.Components
            .Where(c => !c.IsLightSource)
            .SelectMany(c => ComponentPins.Of(c.Component).Select(pin => (c, pin)))
            .Where(x => !wired.Contains(x.pin.Pin) && x.pin.Pin.LogicalPin?.MatterType == MatterType.Light)
            .Select(x => (x.c, x.pin, Power: Power(fields, x.pin.Pin.LogicalPin.IDOutFlow),
                PowerMw: AbsoluteMw(absolute, new[] { x.pin.Pin.LogicalPin.IDOutFlow })))
            .Where(x => x.Power > DarkPower)
            .Select(x => (object)new
            {
                Pin = $"{x.c.Component.Identifier}.{x.pin.Name}",
                Power = Math.Round(x.Power, PowerDecimals),
                PowerDb = Db(x.Power),
                PowerMw = x.PowerMw,
                PowerDbm = Dbm(x.PowerMw),
            })
            .ToList();
    }

    private static IReadOnlyList<object> DescribeWires(DesignCanvasViewModel canvas)
    {
        var flows = canvas.PowerFlowVisualizer.CurrentResult?.ConnectionFlows;
        return canvas.Connections.Select(c =>
        {
            ConnectionPowerFlowInfo? flow = null;
            if (flows != null && flows.TryGetValue(c.Connection.Id, out var f))
                flow = new ConnectionPowerFlowInfo(Math.Round(f.InputPower, 8), Math.Round(f.OutputPower, 8), Math.Round(f.NormalizedPowerDb, 2));
            return (object)new
            {
                Id = c.Connection.Id,
                From = $"{c.Connection.StartPin.ParentComponent.Identifier}.{c.Connection.StartPin.Name}",
                To = $"{c.Connection.EndPin.ParentComponent.Identifier}.{c.Connection.EndPin.Name}",
                Flow = flow,
            };
        }).ToList();
    }

    private static IEnumerable<PhysicalPin> LightPins(Component component) =>
        component.PhysicalPins.Where(p => p.LogicalPin?.MatterType == MatterType.Light);

    private static double Power(IReadOnlyDictionary<Guid, Complex> fields, Guid flowId) =>
        fields.TryGetValue(flowId, out var amplitude) ? amplitude.Magnitude * amplitude.Magnitude : 0;

    private static double? AbsoluteMw(IReadOnlyDictionary<Guid, Complex>? absolute, IEnumerable<Guid> flowIds) =>
        absolute == null ? null : flowIds.Sum(id => AbsoluteFieldScaling.PowerAt(absolute, id).Milliwatts);

    /// <summary>10·log10 of a linear power, floored at −100 dB for dark ports.</summary>
    public static double Db(double linear) => Math.Round(10 * Math.Log10(Math.Max(linear, 1e-10)), 2);

    /// <summary>Absolute power in dBm; null for unknown or zero power because JSON cannot encode −∞.</summary>
    public static double? Dbm(double? milliwatts) => milliwatts is > 0
        ? OpticalPower.FromMilliwatts(milliwatts.Value).Dbm
        : null;
}

/// <summary>Received power of one output coupler.</summary>
/// <param name="Component">Output component id.</param>
/// <param name="Power">Linear received power.</param>
/// <param name="Name">Display name of the output component.</param>
public sealed record OutputPower(string Component, double Power, string? Name = null);

/// <summary>Power entering and leaving one wire, and its level relative to the brightest wire.</summary>
public sealed record ConnectionPowerFlowInfo(double PowerIn, double PowerOut, double RelativeDb);
