using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Consumes the exact output verified by the Python modeler conversion tests.</summary>
[Collection("LocalizationSingleton")]
public class Tidy3dFieldPipelineTests
{
    public static string Fixture => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tidy3d-field.json")))!.ToJsonString();

    public static FdtdSMatrixResult Parse(string? json = null) => FdtdJsonContract.ParseOutput(
        json ?? Fixture, request: new FdtdSMatrixRequest
        {
            CaptureField = true,
            Polygons = new[] { new FdtdPolygon { Layer = 1, Points = new[]
            {
                new FdtdPoint(0, 0), new FdtdPoint(4, 0), new FdtdPoint(4, .4), new FdtdPoint(0, .4)
            } } }
        }, solverLabel: "Tidy3D");

    [AvaloniaTheory]
    [InlineData(.2)]
    [InlineData(.11)]
    public async Task PythonConversion_ParserStoreBudgetViewer_TwoWavelengths(double sliceZ)
    {
        var fixture = JsonNode.Parse(Fixture)!;
        fixture["field"]!["slice_z"] = sliceZ;
        var result = Parse(fixture.ToJsonString());
        result.Success.ShouldBeTrue();
        result.FieldError.ShouldBeNull();
        var field = result.Field.ShouldNotBeNull();
        field.SourceLabel.ShouldBe("Tidy3D 3D");
        field.Is3D.ShouldBeTrue();
        field.SliceZ.ShouldBe(sliceZ);
        field.ExcitedPort.ShouldBe("in");
        field.Width.ShouldBe(3);
        field.Height.ShouldBe(3);
        field.MinX.ShouldBe(0);
        field.MaxX.ShouldBe(4);
        field.MinY.ShouldBe(-1);
        field.MaxY.ShouldBe(3);
        field.Outline.Single().Points[2].ShouldBe(new FdtdPoint(4, .4));
        field.Intensity[0][0].ShouldBe(1);
        field.Intensity[1][8].ShouldBe(1);
        field.Intensity[0][1].ShouldBe(.689189f, .001f);
        field.Intensity[0][3].ShouldBe(.702703f, .001f);
        field.PortPower!.InputModePower.ShouldBe(4);
        field.PortPower.OutputModePower.ShouldBe(1);
        var check = FdtdFieldPowerCheck.Evaluate(field.PortPower, result).ShouldNotBeNull();
        check.FieldTransmission.ShouldBe(.25);
        check.SMatrixTransmission.ShouldBe(.25);
        check.Agrees.ShouldBeTrue();
        double.IsNaN(check.TotalTransmission).ShouldBeTrue();
        var directory = Path.Combine(Path.GetTempPath(), "tidy3d-field-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FdtdFieldStore(directory);
            var saved = store.Save("fixture", field);
            saved.Bytes.ShouldBeLessThan(FdtdFieldBudget.MaxEncodedBytes);
            var loaded = store.TryLoad("fixture", out var error).ShouldNotBeNull();
            error.ShouldBeNull();
            loaded.SliceZ.ShouldBe(sliceZ);
            double.IsNaN(loaded.PortPower!.InputFlux).ShouldBeTrue();
            loaded.Intensity[0].ShouldBe(field.Intensity[0]);
            var vm = new FdtdFieldViewModel();
            await vm.ShowAsync(loaded, check, saved.Bytes);
            vm.HasAnimation.ShouldBeFalse();
            vm.TogglePlayCommand.Execute(null);
            vm.IsPlaying.ShouldBeFalse();
            vm.SourceText.ShouldContain("Tidy3D 3D");
            vm.SelectedWavelengthIndex = 0;
            vm.WavelengthLabels[0].ShouldBe("1500 nm");
            var first = vm.CurrentImage;
            vm.SelectedWavelengthIndex = 1;
            vm.WavelengthLabels[1].ShouldBe("1600 nm");
            vm.CurrentImage.ShouldNotBeSameAs(first);
            vm.PowerCheckAgrees.ShouldBeTrue();
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("dimensions")]
    [InlineData("overflow")]
    [InlineData("nonfinite")]
    [InlineData("absent")]
    [InlineData("extraction")]
    [InlineData("wrong_type")]
    [InlineData("error_type")]
    [InlineData("empty")]
    public void OptionalFieldFailures_PreserveIdenticalSParameters(string failure)
    {
        var root = JsonNode.Parse(Fixture)!;
        switch (failure)
        {
            case "dimensions": root["field"]!["width"] = 4; break;
            case "overflow": root["field"]!["width"] = int.MaxValue; break;
            case "nonfinite": root["field"]!["intensity_f16"]![0] = "AHwAfAB8AHwAfAB8AHwAfAB8"; break;
            case "absent": root.AsObject().Remove("field"); break;
            case "extraction": root.AsObject().Remove("field"); root["field_error"] = "fixture extraction failure"; break;
            case "wrong_type": root["field"] = 42; break;
            case "error_type": root["field_error"] = 42; break;
            case "empty": root["field"]!["wavelengths"] = new JsonArray(); root["field"]!["intensity_f16"] = new JsonArray(); break;
        }
        var result = Parse(root.ToJsonString());
        result.Success.ShouldBeTrue();
        result.Field.ShouldBeNull();
        result.FieldError.ShouldNotBeNullOrEmpty();
        var baseline = Parse();
        result.Wavelengths.ShouldBe(baseline.Wavelengths);
        result.Ports.ShouldBe(baseline.Ports);
        result.Entries.Select(e => e.Key).ShouldBe(baseline.Entries.Select(e => e.Key));
        foreach (var (actual, expected) in result.Entries.Zip(baseline.Entries))
            actual.Values.ShouldBe(expected.Values);
    }

    [Fact]
    public void BudgetOverflow_DoesNotInventAStoredField()
    {
        var field = Parse().Field!;
        Should.Throw<InvalidOperationException>(() => FdtdFieldBudget.Fit(field, maxBytes: 1));
        field.Intensity[0][0].ShouldBe(1);
    }

    [Fact]
    public void MismatchingModePower_IsNotReportedAsAgreement()
    {
        var result = Parse();
        var power = result.Field!.PortPower! with { OutputModePower = 2 };
        var check = FdtdFieldPowerCheck.Evaluate(power, result).ShouldNotBeNull();
        check.FieldTransmission.ShouldBe(.5);
        check.SMatrixTransmission.ShouldBe(.25);
        check.Agrees.ShouldBeFalse();
    }
}
