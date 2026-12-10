using System.Globalization;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using Shouldly;
using UnitTests.Integration;
using Xunit.Abstractions;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>The unchanged shipped design has real optical feedback despite its acyclic ideal logic topology.</summary>
public sealed class PassiveNetworkFullAdderTests(ITestOutputHelper output)
{
    /// <summary>A passing rejection documents the acceptance blocker; it does not certify full-adder traversal.</summary>
    [Fact]
    public async Task ShippedFullAdderReflectionCycleIsExplicitlyUnsupportedWithoutPartialSuccess()
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(
            Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Logic Gate Full Adder.lun"));
        var snapshot = PassiveNetworkSnapshot.Capture(canvas.Components.Select(vm => vm.Component).ToArray(),
            canvas.Connections.Select(vm => vm.Connection).ToArray(), 1550);
        var wire = canvas.Connections.Select(vm => vm.Connection).Single(wire =>
            wire.StartPin.ParentComponent.Identifier == "Waveguide Crossing_1506"
            && wire.EndPin.ParentComponent.Identifier == "Waveguide Crossing_1507");
        wire.StartPin.Name.ShouldBe("port 3");
        wire.EndPin.Name.ShouldBe("port 3");
        wire.TransmissionCoefficient.Magnitude.ShouldBeGreaterThan(0);
        foreach (var port in new[] { wire.StartPin, wire.EndPin })
        {
            var matrix = port.ParentComponent.WaveLengthToSMatrixMap[1550];
            var pin = port.LogicalPin!;
            var reflection = matrix.SMat[matrix.PinReference[pin.IDOutFlow], matrix.PinReference[pin.IDInFlow]];
            (reflection - new Complex(-0.01, 0)).Magnitude.ShouldBeLessThan(1e-14);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{port.ParentComponent.Identifier} ({port.ParentComponent.Id}) / {port.Name}: " +
                $"in={pin.IDInFlow}, out={pin.IDOutFlow}, reflection={reflection}; wavelength=1550 nm; source=generic"));
        }
        var evaluation = snapshot.EvaluateAsync(snapshot.PrimaryInputs.ToDictionary(pin => pin, _ => Complex.One),
            snapshot.BiasInputs.ToDictionary(pin => pin, _ => Complex.One));
        var error = await Should.ThrowAsync<NotSupportedException>(() => evaluation);
        error.Message.ShouldContain("cycles/optical feedback");
        evaluation.IsCompletedSuccessfully.ShouldBeFalse();
    }
}
