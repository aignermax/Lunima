using System.Globalization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.Services.Localization;
using System.Text.Json;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

[Collection("LocalizationSingleton")]
public class ComponentFdtdPortWidthTests
{
    [Theory]
    [InlineData(0.8, 0.8, 0)]
    [InlineData(0.8, 1.2, 0)]
    [InlineData(0.8, 1.2, 90)]
    [InlineData(0.8, 1.2, 37)]
    public void GeometryUsesCrossSectionAtEachPin(double input, double output, double angle)
    {
        var request = Build(input, output, angle);
        request.Ports[0].Width.ShouldBe(input, 1e-8);
        request.Ports[1].Width.ShouldBe(output, 1e-8);
        request.GeometryWarnings.ShouldBeEmpty();
    }

    [Fact]
    public void DeclaredWidthWinsOverGeometry()
    {
        var request = Build(0.8, 1.2, declared: 0.65);
        request.Ports[0].Width.ShouldBe(0.65);
        request.Ports[1].Width.ShouldBe(1.2, 1e-8);
        request.GeometryWarnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("en", "Warning:", "0.5")]
    [InlineData("de", "Warnung:", "0,5")]
    [InlineData("es", "Advertencia:", "0,5")]
    [InlineData("ja", "警告:", "0.5")]
    [InlineData("zh-Hans", "警告：", "0.5")]
    public void MissingGeometryLocalizesWarningAndPreservesInvariantSerialization(string language, string prefix, string number)
    {
        var previous = CultureInfo.CurrentCulture;
        var previousLanguage = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            LocalizationService.Instance.SetLanguage(language);
            var request = ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
            {
                Pins = [new() { Name = "a0", X = 100, Y = 100 }],
                Polygons = [Polygon(0.8, 0.8, 0)],
            }, ["input"]);
            request.Ports[0].Width.ShouldBe(0.5);
            request.GeometryWarnings.Single().PortName.ShouldBe("input");
            request.GeometryWarnings.Single().FallbackWidthUm.ShouldBe(0.5);
            FdtdGeometryWarningText.Format(request.GeometryWarnings.Single()).ShouldContain("'input'");
            FdtdGeometryWarningText.Format(request.GeometryWarnings.Single()).ShouldContain(prefix);
            FdtdGeometryWarningText.Format(request.GeometryWarnings.Single()).ShouldContain(number + " µm");
            JsonSerializer.Serialize(request.Ports[0]).ShouldContain("\"Width\":0.5");
            request.WithTimeout(TimeSpan.FromMinutes(1)).GeometryWarnings.ShouldBe(request.GeometryWarnings);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            LocalizationService.Instance.SetLanguage(previousLanguage);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.8")]
    public void PreviewJsonCarriesOptionalWidth(string? width)
    {
        var field = width == null ? "" : ",\"width\":" + width;
        var json = "{\"success\":true,\"bbox\":{\"xmin\":0,\"ymin\":0,\"xmax\":20,\"ymax\":1}," +
            "\"pins\":[{\"name\":\"a0\",\"x\":0,\"y\":0" + field + "}]}";
        var preview = NazcaComponentPreviewService.ParseOutput(json);
        preview.Success.ShouldBeTrue();
        preview.Pins.Single().Width.ShouldBe(width == "0.8" ? 0.8 : null);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidDeclaredWidthUsesGeometry(double width) =>
        Build(0.8, 0.8, declared: width).Ports[0].Width.ShouldBe(0.8, 1e-8);

    [Fact]
    public void CoreLayerAndConnectedIntervalExcludeNearbyGuides()
    {
        var request = ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
        {
            Pins = [new() { X = 10, Angle = 0 }],
            Polygons = [Polygon(0.8, 0.8, 0), new() { Layer = 1,
                Vertices = [(0, 2), (20, 2), (20, 4), (0, 4)] },
                new() { Layer = 99, Vertices = [(0, -5), (20, -5), (20, 5), (0, 5)] }],
        }, []);
        request.Ports[0].Width.ShouldBe(0.8, 1e-8);
    }

    [Fact]
    public void ConcaveGapDoesNotBecomeAFalseWaveguide()
    {
        var request = ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
        {
            Pins = [new() { X = 10 }],
            Polygons = [new() { Layer = 1,
                Vertices = [(0, -2), (20, -2), (20, -1), (5, -1), (5, 1), (20, 1), (20, 2), (0, 2)] }],
        }, []);
        request.Ports[0].Width.ShouldBe(0.5);
        request.GeometryWarnings.Count.ShouldBe(1);
    }

    [Fact]
    public void TouchingCorePolygonsAreMeasuredAsOneCrossSection()
    {
        var request = ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
        {
            Pins = [new() { X = 10 }],
            Polygons = [new() { Layer = 1, Vertices = [(0, -0.4), (20, -0.4), (20, 0), (0, 0)] },
                new() { Layer = 1, Vertices = [(0, 0), (20, 0), (20, 0.4), (0, 0.4)] }],
        }, []);
        request.Ports[0].Width.ShouldBe(0.8, 1e-8);
    }

    private static FdtdSMatrixRequest Build(double input, double output, double angle = 0, double? declared = null)
    {
        var end = Rotate(20, 0, angle);
        return ComponentFdtdRequestFactory.BuildFromPreview(new NazcaPreviewResult
        {
            Polygons = [Polygon(input, output, angle)],
            Pins = [new() { Name = "a0", Angle = angle + 180, Width = declared },
                new() { Name = "b0", X = end.X, Y = end.Y, Angle = angle }],
        }, ["in", "out"]);
    }

    private static NazcaPreviewPolygon Polygon(double input, double output, double angle) => new()
    {
        Layer = 1,
        Vertices = new[] { (0.0, -input / 2), (20.0, -output / 2), (20.0, output / 2), (0.0, input / 2) }
            .Select(p => Rotate(p.Item1, p.Item2, angle)).ToArray(),
    };

    private static (double X, double Y) Rotate(double x, double y, double angle)
    {
        var radians = angle * Math.PI / 180;
        return (x * Math.Cos(radians) - y * Math.Sin(radians), x * Math.Sin(radians) + y * Math.Cos(radians));
    }
}
