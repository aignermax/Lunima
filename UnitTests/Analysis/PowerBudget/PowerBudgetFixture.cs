using System.Numerics;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.Photodetection;
using CAP_Core.LightCalculation.Snapshots;
using static UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle;

namespace UnitTests.Analysis.PowerBudget;

internal sealed class PowerBudgetFixture
{
    internal Component Source { get; } = CreateComponent(2, (0, 1, Complex.One));
    internal Component Attenuator { get; } = CreateComponent(2, (0, 1, new Complex(Math.Pow(10, -2.0 / 20), 0)));
    internal Component Receiver { get; } = CreateComponent(1);
    internal Component EdgeA { get; } = CreateComponent(2, (0, 1, Complex.One));
    internal Component EdgeB { get; } = CreateComponent(2, (0, 1, Complex.One));
    internal ComponentGroup ChipA { get; } = new("A");
    internal ComponentGroup ChipB { get; } = new("B");
    internal WaveguideConnection[] Wires { get; }
    internal Component[] Components => [Source, Attenuator, ChipA, ChipB, Receiver];

    internal PowerBudgetFixture()
    {
        Source.Name = "laser";
        Attenuator.Name = "attenuator";
        Receiver.Name = "detector";
        EdgeA.Name = "edge-a";
        EdgeB.Name = "edge-b";
        EdgeA.TemplateName = EdgeB.TemplateName = "Edge Coupler";
        EdgeA.WidthMicrometers = EdgeB.WidthMicrometers = 100;
        EdgeA.HeightMicrometers = EdgeB.HeightMicrometers = 19;
        EdgeA.PhysicalPins[1].Name = EdgeB.PhysicalPins[0].Name = "fiber";
        EdgeA.PhysicalPins[1].OffsetXMicrometers = 100;
        EdgeA.PhysicalPins[1].OffsetYMicrometers = EdgeB.PhysicalPins[0].OffsetYMicrometers = 9.5;
        EdgeA.PhysicalPins[1].AngleDegrees = 0;
        EdgeB.PhysicalPins[0].AngleDegrees = 180;
        EdgeB.PhysicalX = 100;
        ChipA.AddChild(EdgeA);
        ChipB.AddChild(EdgeB);
        ChipB.MoveGroup(0, 1.5);
        Wires = [Wire(Source, 1, Attenuator, 0), Wire(Attenuator, 1, EdgeA, 0, 10000),
            Wire(EdgeA, 1, EdgeB, 0), Wire(EdgeB, 1, Receiver, 0)];
        Wires[1].PropagationLossDbPerCm = 1.25;
    }

    internal PowerBudgetInput Capture(double launchDbm = 0, PhotodetectorDescription? detector = null) =>
        PowerBudgetCapture.Capture(Components, Wires,
            [new SimulationSourceInput(Source.PhysicalPins[0].LogicalPin.IDInFlow, 1550, Complex.One, Math.Pow(10, launchDbm / 10))],
            [new(Receiver.PhysicalPins[0].LogicalPin.IDInFlow, Receiver.Name, detector ?? PhotodetectorResolver.Generic)]);
}
