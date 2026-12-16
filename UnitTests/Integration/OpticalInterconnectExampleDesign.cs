using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using UnitTests.Components;

namespace UnitTests.Integration;

/// <summary>
/// Builds the "Optical Interconnect - Chiplet Link" example from the bundled demo PDK.
/// Transmitter chiplet: grating coupler fed by a 2 mW laser → balanced Mach-Zehnder
/// modulator (1x2 MMI, two phase shifters as push-pull arms, 1x2 MMI as combiner) →
/// waveguide → edge coupler at the chiplet edge. Receiver chiplet: edge coupler → waveguide →
/// photodetector. Both edge couplers only pass light on (laser off). Phase shifters at 0° put
/// the modulator in its on state, so the CW simulation gives the mark level of the link.
/// </summary>
public sealed class OpticalInterconnectExampleDesign
{
    public const string TransmitterName = "Transmitter Chiplet";
    public const string ReceiverName = "Receiver Chiplet";
    public const string LaserId = "tx_laser";
    public const string DetectorId = "rx_pd";

    /// <summary>Laser output power of the example: 2 mW (3 dBm).</summary>
    public const double LaserPowerMw = 2.0;

    private const double AxisY = 100;
    private const double SplitterX = 110;
    private const double ArmX = 260;
    private const double TopArmY = 30;
    private const double BottomArmY = 110;
    private const double CombinerX = 830;

    private OpticalInterconnectExampleDesign(DesignCanvasViewModel canvas, ComponentGroup transmitter,
        ComponentGroup receiver, List<ComponentTemplate> templates, PdkDraft demoPdk)
    {
        Canvas = canvas;
        Transmitter = transmitter;
        Receiver = receiver;
        Templates = templates;
        DemoPdk = demoPdk;
    }

    public DesignCanvasViewModel Canvas { get; }
    public ComponentGroup Transmitter { get; }
    public ComponentGroup Receiver { get; }
    public List<ComponentTemplate> Templates { get; }
    public PdkDraft DemoPdk { get; }

    /// <summary>Builds both chiplets, aligns the receiver to the transmitter's facet and routes the facet link.</summary>
    public static OpticalInterconnectExampleDesign BuildComposed()
    {
        var demo = MultiProcessChipletJourneyDesign.LoadPdk(ChipletEdgeCouplerJourneyDesign.DemoPdkFile);
        var templates = new[] { "Grating Coupler", "1x2 MMI Splitter", "Phase Shifter", "Straight Waveguide 100µm",
            "Edge Coupler", "Photodetector" }.ToDictionary(name => name, name => MultiProcessChipletJourneyDesign.TemplateFor(demo, name));
        var canvas = new DesignCanvasViewModel();

        var laser = Place(canvas, LaserId, templates["Grating Coupler"], 0, AxisY - 9.5);
        laser.LaserOutputPowerMw = LaserPowerMw;
        var splitter = Place(canvas, "tx_mzm_split", templates["1x2 MMI Splitter"], SplitterX, AxisY - 27.5);
        var armTop = Place(canvas, "tx_mzm_arm_a", templates["Phase Shifter"], ArmX, TopArmY);
        var armBottom = Place(canvas, "tx_mzm_arm_b", templates["Phase Shifter"], ArmX, BottomArmY);
        var combiner = Place(canvas, "tx_mzm_combine", templates["1x2 MMI Splitter"], CombinerX, AxisY - 27.5);
        Rotate180(combiner);
        var txWaveguide = Place(canvas, "tx_wg", templates["Straight Waveguide 100µm"], 920, AxisY - 5);
        var txFacet = Place(canvas, "tx_ec", templates["Edge Coupler"], 1030, AxisY - 9.5);
        Rotate180(txFacet);
        txFacet.LaserEnabled = false;

        Wire(canvas, Pin(laser, "waveguide"), Pin(splitter, "in"));
        Route(canvas, Pin(splitter, "out1"), Pin(armTop, "in"));
        Route(canvas, Pin(splitter, "out2"), Pin(armBottom, "in"));
        Route(canvas, Pin(armTop, "out"), Pin(combiner, "out2"));
        Route(canvas, Pin(armBottom, "out"), Pin(combiner, "out1"));
        Wire(canvas, Pin(combiner, "in"), Pin(txWaveguide, "a0"));
        Wire(canvas, Pin(txWaveguide, "b0"), Pin(txFacet, "waveguide"));

        var rxFacet = Place(canvas, "rx_ec", templates["Edge Coupler"], 2000, AxisY - 9.5);
        rxFacet.LaserEnabled = false;
        var rxWaveguide = Place(canvas, "rx_wg", templates["Straight Waveguide 100µm"], 2110, AxisY - 5);
        var detector = Place(canvas, DetectorId, templates["Photodetector"], 2220, AxisY - 27.5);
        Wire(canvas, Pin(rxFacet, "waveguide"), Pin(rxWaveguide, "a0"));
        Wire(canvas, Pin(rxWaveguide, "b0"), Pin(detector, "in"));

        var transmitter = Group(canvas, TransmitterName, laser, splitter, armTop, armBottom, combiner, txWaveguide, txFacet);
        var receiver = Group(canvas, ReceiverName, rxFacet, rxWaveguide, detector);
        LinkFacets(canvas, transmitter, receiver);
        return new OpticalInterconnectExampleDesign(canvas, transmitter, receiver, templates.Values.ToList(), demo);
    }

    private static void LinkFacets(DesignCanvasViewModel canvas, ComponentGroup transmitter, ComponentGroup receiver)
    {
        var txFiber = ChipletEdgeCouplerJourneyDesign.ExposedPin(transmitter, "tx_ec_fiber");
        var rxFiber = ChipletEdgeCouplerJourneyDesign.ExposedPin(receiver, "rx_ec_fiber");
        var (ax, ay) = txFiber.GetAbsolutePosition();
        var (bx, by) = rxFiber.GetAbsolutePosition();
        receiver.MoveGroup(ax - bx, ay - by);
        var path = canvas.Router.Route(txFiber, rxFiber);
        path.IsBlockedFallback.ShouldBeFalse("the edge-coupler abutment must not fall back to a blocked route");
        var link = canvas.ConnectPinsWithCachedRoute(txFiber, rxFiber, path);
        link.ShouldNotBeNull("the cross-chiplet edge-coupler link must be created");
        link!.Connection.IsRouteFrozen = true;
    }

    private static Component Place(DesignCanvasViewModel canvas, string identifier, ComponentTemplate template,
        double x, double y)
    {
        var component = ComponentTemplates.CreateFromTemplate(template, x, y);
        component.Identifier = identifier;
        canvas.AddComponent(component, template.Name, template.PdkSource);
        return component;
    }

    private static void Rotate180(Component component)
    {
        ComponentPoseTransform.Rotate90CounterClockwise(component);
        ComponentPoseTransform.Rotate90CounterClockwise(component);
    }

    private static ComponentGroup Group(DesignCanvasViewModel canvas, string name, params Component[] children)
    {
        var command = new CreateGroupCommand(canvas,
            children.Select(c => canvas.Components.Single(vm => vm.Component == c)).ToList(), name);
        command.Execute();
        return command.CreatedGroup.ShouldNotBeNull($"grouping '{name}' must succeed");
    }

    private static void Wire(DesignCanvasViewModel canvas, PhysicalPin from, PhysicalPin to)
    {
        var (_, fromY) = from.GetAbsolutePosition();
        var (_, toY) = to.GetAbsolutePosition();
        fromY.ShouldBe(toY, 1e-6,
            $"{from.ParentComponent.Identifier}.{from.Name} and {to.ParentComponent.Identifier}.{to.Name} must be colinear");
        var connection = canvas.ConnectPinsWithCachedRoute(from, to, MultiProcessChipletJourneyDesign.StraightPath(from, to));
        connection.ShouldNotBeNull($"route {from.Name} -> {to.Name} must be created");
        connection!.Connection.IsRouteFrozen = true;
    }

    /// <summary>Routes an S-bend with the real router (modulator arms), frozen into the chiplet.</summary>
    private static void Route(DesignCanvasViewModel canvas, PhysicalPin from, PhysicalPin to)
    {
        var path = canvas.Router.Route(from, to);
        path.IsBlockedFallback.ShouldBeFalse($"route {from.ParentComponent.Identifier}.{from.Name} must not be blocked");
        var connection = canvas.ConnectPinsWithCachedRoute(from, to, path);
        connection.ShouldNotBeNull($"route {from.Name} -> {to.Name} must be created");
        connection!.Connection.IsRouteFrozen = true;
    }

    private static PhysicalPin Pin(Component component, string pinName) =>
        component.PhysicalPins.Single(p => p.Name == pinName);
}
