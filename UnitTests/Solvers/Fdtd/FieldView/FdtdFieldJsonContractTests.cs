using System.Text.Json;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>The "field" part of the Meep bridge output (scripts/fdtd_field_capture.py).</summary>
public class FdtdFieldJsonContractTests
{
    private static readonly FdtdPolygon Outline = new()
    {
        Layer = 1,
        Points = new[] { new FdtdPoint(0, -0.25), new FdtdPoint(2, -0.25), new FdtdPoint(2, 0.25), new FdtdPoint(0, 0.25) },
    };

    [Fact]
    public void ParseOutput_WithField_ReadsGridMapsPortPowerAndAttachesTheRequestOutline()
    {
        var request = new FdtdSMatrixRequest { Polygons = new[] { Outline }, CaptureField = true };

        var result = FdtdJsonContract.ParseOutput(Output(FieldJson()), request: request, solverLabel: "Meep");

        result.Success.ShouldBeTrue();
        result.Entries.Count.ShouldBe(1);
        var field = result.Field.ShouldNotBeNull();
        field.Width.ShouldBe(2);
        field.Height.ShouldBe(2);
        field.MinX.ShouldBe(-1.0);
        field.MaxY.ShouldBe(1.5);
        field.SourceLabel.ShouldBe("Meep 2D");
        field.Intensity.Single().ShouldBe(new[] { 0f, 0.25f, 0.5f, 1f });
        field.Frames.Single().ShouldBe(new[] { -1f, 0f, 0.5f, 1f });
        field.FrameTimes.ShouldBe(new[] { 21.0 });
        field.Outline.Single().ShouldBeSameAs(Outline);
        var power = field.PortPower.ShouldNotBeNull();
        power.OutputPort.ShouldBe("o2");
        power.Transmission.ShouldBe(0.8, 1e-12);
        power.TotalTransmission.ShouldBe(0.99, 1e-12);
    }

    [Fact]
    public void ParseOutput_WithoutField_HasNoFieldAndNoError()
    {
        var result = FdtdJsonContract.ParseOutput(Output(null));

        result.Success.ShouldBeTrue();
        result.Field.ShouldBeNull();
        result.FieldError.ShouldBeNull();
    }

    [Fact]
    public void ParseOutput_MalformedField_KeepsTheSMatrixAndReportsWhy()
    {
        var broken = FieldJson().Replace("\"height\": 2", "\"height\": 3");

        var result = FdtdJsonContract.ParseOutput(Output(broken));

        result.Success.ShouldBeTrue();
        result.Entries.Count.ShouldBe(1);
        result.Field.ShouldBeNull();
        result.FieldError.ShouldNotBeNull();
        result.FieldError.ShouldContain("Malformed field");
    }

    [Fact]
    public void ParseOutput_CaptureErrorFromTheSolver_IsSurfaced()
    {
        var json = Output(null).Replace("\"success\": true", "\"success\": true, \"field\": null, \"field_error\": \"get_dft_array failed\"");

        var result = FdtdJsonContract.ParseOutput(json);

        result.Field.ShouldBeNull();
        result.FieldError.ShouldBe("get_dft_array failed");
    }

    [Fact]
    public void SerialiseRequest_CarriesTheCaptureFlag()
    {
        var json = FdtdJsonContract.SerialiseRequest(new FdtdSMatrixRequest { CaptureField = true }, "");

        JsonDocument.Parse(json).RootElement.GetProperty("capture_field").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public void DecodeHalfs_ReadsLittleEndianFloat16()
    {
        FdtdFieldJsonContract.DecodeHalfs(Halfs(1f, -0.5f)).ShouldBe(new[] { 1f, -0.5f });
        Should.Throw<InvalidDataException>(() => FdtdFieldJsonContract.DecodeHalfs(Convert.ToBase64String(new byte[3])));
    }

    private static string Output(string? field) =>
        "log line\n{\"success\": true, \"is_3d\": false, \"ports\": [\"o1\", \"o2\"], \"wavelengths\": [1.55], " +
        "\"s\": {\"o2@0,o1@0\": [[0.8, 0.1]]}, \"energy_sum_per_input\": {\"o1@0\": 0.65}" +
        (field == null ? "" : ", \"field\": " + field) + "}\n";

    private static string FieldJson() => $$"""
        {"width": 2, "height": 2, "x_min": -1.0, "y_min": -0.5, "x_max": 1.0, "y_max": 1.5, "slice_z": 0.0,
         "excited_port": "o1", "snapshot_component": "Ez", "wavelengths": [1.55],
         "intensity_f16": ["{{Halfs(0f, 0.25f, 0.5f, 1f)}}"], "frames_f16": ["{{Halfs(-1f, 0f, 0.5f, 1f)}}"],
         "frame_times": [21.0],
         "port_power": {"input_port": "o1", "output_port": "o2", "wavelength": 1.55,
                        "input_flux": 1.0, "output_flux": 0.99, "input_mode_power": 1.0, "output_mode_power": 0.8} }
        """.Replace("\n", " ").Replace("\r", " ");

    private static string Halfs(params float[] values)
    {
        var bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteHalfLittleEndian(bytes.AsSpan(i * 2), (Half)values[i]);
        return Convert.ToBase64String(bytes);
    }
}
