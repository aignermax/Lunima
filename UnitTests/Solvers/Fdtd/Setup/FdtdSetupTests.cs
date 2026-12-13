using System.Text.Json.Nodes;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.Setup;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using Xunit;

namespace UnitTests.Solvers.Fdtd.Setup;

public class FdtdSetupTests
{
    internal static string Fixture(string backend) => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
        "Solvers", "Fdtd", "Setup", "Fixtures", backend + ".json")))!.ToJsonString();

    internal static FdtdSetup Setup(string backend = "meep") =>
        FdtdJsonContract.ParseOutput(Fixture(backend)).Setup!;

    [Theory]
    [InlineData("meep", false, .1, .3, 1.9)]
    [InlineData("meep3d", true, .1, .3, 1.9)]
    [InlineData("tidy3d", true, -.08, 0, 2)]
    public void Contract_PreservesSolverCoordinates(string backend, bool is3D, double sourceX, double monitorX, double monitorY)
    {
        var result = FdtdJsonContract.ParseOutput("solver log\n" + Fixture(backend));
        result.Success.ShouldBeTrue(result.Error);
        result.SetupError.ShouldBeNull();
        var setup = result.Setup!;
        setup.Is3D.ShouldBe(is3D);
        setup.Sources.Single().Center[0].ShouldBe(sourceX);
        setup.Monitors[0].Center[0].ShouldBe(monitorX);
        setup.Monitors[1].Center[1].ShouldBe(monitorY);
        setup.Sources.Single().Direction.ShouldBe(new double[] { 1, 0, 0 });
        setup.Pml[0].ShouldBe(new double[] { 1.5, 1.5 });
    }

    [Fact]
    public void PlanesAndOutline_UseOneTransformIncludingGpluginsOffsets()
    {
        var setup = Setup();
        var field = SyntheticFieldFactory.Bend();
        var transform = FdtdFieldViewTransform.Fit(setup.CellMin[0], setup.CellMin[1],
            setup.CellMax[0], setup.CellMax[1], 600, 400);
        var port = transform.ToView(0, 0);
        var source = transform.ToView(setup.Sources[0].Center[0], setup.Sources[0].Center[1]);
        var monitor = transform.ToView(setup.Monitors[0].Center[0], setup.Monitors[0].Center[1]);
        (source.X - port.X).ShouldBe(.1 * transform.Scale, 1e-8);
        (monitor.X - port.X).ShouldBe(.3 * transform.Scale, 1e-8);
        source.Y.ShouldBe(port.Y);
        var edge = field.Outline.Single().Points[0];
        edge.X.ShouldBe(0, 1e-8);
        Math.Abs(transform.ToView(edge.X, edge.Y).Y - port.Y).ShouldBe(.25 * transform.Scale, 1e-8);
    }

    [Fact]
    public void MalformedSetup_DoesNotLoseTheMatrix()
    {
        var json = JsonNode.Parse(Fixture("meep"))!;
        json["setup"]!["pml"]![0]![0] = -1;
        var result = FdtdJsonContract.ParseOutput(json.ToJsonString());
        result.Success.ShouldBeTrue();
        result.Setup.ShouldBeNull();
        result.SetupError.ShouldContain("PML");
    }

    [Fact]
    public void Hints_CheckPlaneExtentsNotOnlyCentresAndIgnoreInactiveZ()
    {
        var setup = Setup() with { Wavelength = .1, Pml = new[] { new[] { .1, .1 }, new[] { .1, .1 }, new[] { 0.0, 0.0 } } };
        setup.Hints().ShouldBeEmpty();
        var plane = setup.Monitors[0] with { Size = new double[] { 0, 20, 0 } };
        (setup with { Monitors = new[] { plane } }).Hints().ShouldContain(new FdtdSetupHint("o1", "Clipped"));
        Setup().Hints().ShouldContain(new FdtdSetupHint("o1", "NearPml"));
    }

    [Fact]
    public void StoredField_RoundTripsSetupAndOldFieldsRemainReadable()
    {
        var field = SyntheticFieldFactory.Bend() with { Setup = Setup() };
        var restored = FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(field));
        restored.Setup!.Sources[0].Center.ShouldBe(field.Setup.Sources[0].Center);
        FdtdFieldCodec.Decode(FdtdFieldCodec.Encode(field with { Setup = null })).Setup.ShouldBeNull();
    }
}
