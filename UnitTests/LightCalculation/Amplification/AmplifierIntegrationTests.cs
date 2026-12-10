using System.Numerics;
using CAP.Avalonia.ViewModels.Analysis;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Amplification;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Amplification;

/// <summary>Declared gain end to end through the group builder and the transient context.</summary>
public class AmplifierIntegrationTests
{
    private static readonly SoaDescription Soa20Db = new(20, 10, 7, 1550, "generic", "Test amplifier");

    /// <summary>A two-port whose transfers in both directions have field gain 10 (20 dB) at every wavelength.</summary>
    private static Component Amplifier(bool declared)
    {
        var component = TestComponentFactory.CreateSimpleTwoPortComponent();
        var a = component.PhysicalPins[0].LogicalPin!;
        var b = component.PhysicalPins[1].LogicalPin!;
        foreach (var matrix in component.WaveLengthToSMatrixMap.Values)
            matrix.SetValues(new Dictionary<(Guid, Guid), Complex>
            {
                [(a.IDInFlow, b.IDOutFlow)] = new Complex(10, 0),
                [(b.IDInFlow, a.IDOutFlow)] = new Complex(10, 0),
            });
        if (declared) component.Amplifier = Soa20Db;
        return component;
    }

    private static ComponentGroup Expose(string name, Component child, PhysicalPin input, PhysicalPin output)
    {
        var group = new ComponentGroup(name);
        group.AddChild(child);
        group.AddExternalPin(new GroupPin { Name = "In", InternalPin = input });
        group.AddExternalPin(new GroupPin { Name = "Out", InternalPin = output });
        return group;
    }

    [Fact]
    public void SoaInsideANestedGroup_ComputesItsGainThroughBothLevels()
    {
        var soa = Amplifier(declared: true);
        var inner = Expose("Inner", soa, soa.PhysicalPins[0], soa.PhysicalPins[1]);
        var outer = Expose("Outer", inner, soa.PhysicalPins[0], soa.PhysicalPins[1]);

        var matrices = new ComponentGroupSMatrixBuilder().BuildGroupSMatrixAllWavelengths(outer);

        matrices.ShouldNotBeNull();
        var transfer = matrices!.Values.First().GetNonNullValues()
            [(soa.PhysicalPins[0].LogicalPin!.IDInFlow, soa.PhysicalPins[1].LogicalPin!.IDOutFlow)];
        transfer.Magnitude.ShouldBe(10, 1e-9);
    }

    [Fact]
    public void UndeclaredGainInsideAGroup_IsStillRejected()
    {
        var component = Amplifier(declared: false);
        var group = Expose("Inner", component, component.PhysicalPins[0], component.PhysicalPins[1]);
        Should.Throw<NonConvergentCircuitException>(() =>
            new ComponentGroupSMatrixBuilder().BuildGroupSMatrixAllWavelengths(group));
    }

    [Fact]
    public void TransientContext_GroupsPinsByInstance_AndDeclaresOnlyTheAmplifier()
    {
        var canvas = new DesignCanvasViewModel();
        var first = TestComponentFactory.CreateSimpleTwoPortComponent();
        var second = TestComponentFactory.CreateSimpleTwoPortComponent();
        var soa = Amplifier(declared: true);
        first.HumanReadableName = second.HumanReadableName = "Same name";
        canvas.AddComponent(first, null);
        canvas.AddComponent(second, null);
        canvas.AddComponent(soa, null);

        var context = TransientCircuitFactory.BuildClosureContext(canvas);

        var instances = context.PinOwnerInstanceIds!;
        instances[first.PhysicalPins[0].LogicalPin!.IDInFlow].ShouldBe(first.Id);
        instances[second.PhysicalPins[0].LogicalPin!.IDInFlow].ShouldBe(second.Id);
        first.Id.ShouldNotBe(second.Id);
        context.DeclaredFieldGainByInstance!.Keys.ShouldBe(new[] { soa.Id });
        context.InFlowPinIds!.ShouldContain(soa.PhysicalPins[0].LogicalPin!.IDInFlow);
        context.InFlowPinIds!.ShouldNotContain(soa.PhysicalPins[0].LogicalPin!.IDOutFlow);
    }

    [Fact]
    public void TransientContext_WithoutAmplifiers_DeclaresNothing()
    {
        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(TestComponentFactory.CreateSimpleTwoPortComponent(), null);
        var context = TransientCircuitFactory.BuildClosureContext(canvas);
        context.DeclaredFieldGainByInstance.ShouldBeNull();
        context.InFlowPinIds.ShouldBeNull();
    }
}
