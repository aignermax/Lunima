using CAP.Avalonia.ViewModels.Analysis.EyeDiagram;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Services.GdsImport;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// The Link tab combines the Eye / BER result only while it describes the current design:
/// any design change after the eye run started makes it stale, so it can neither cap nor
/// pass a later link verdict.
/// </summary>
public class EyeResultFreshnessTests
{
    [Fact]
    public async Task LastEye_IsDroppedOnceTheDesignChanges()
    {
        var canvas = await MinimalLink();
        var eye = new EyeDiagramViewModel();
        eye.Configure(canvas);

        await eye.RunEyeAnalysisCommand.ExecuteAsync(null);

        eye.HasResult.ShouldBeTrue($"eye run failed: {eye.StatusText}");
        eye.LastEye.ShouldNotBeNull("an unchanged design keeps its eye result");

        canvas.InvalidateSimulation();

        eye.LastEye.ShouldBeNull("an edit after the eye run makes its BER stale for the Link tab");
    }

    [Fact]
    public async Task LastEye_IsDroppedWhenTheTabIsReconfigured()
    {
        var canvas = await MinimalLink();
        var eye = new EyeDiagramViewModel();
        eye.Configure(canvas);
        await eye.RunEyeAnalysisCommand.ExecuteAsync(null);

        eye.Configure(new DesignCanvasViewModel());

        eye.LastEye.ShouldBeNull();
    }

    /// <summary>Grating coupler (laser on) → 100 µm waveguide → grating coupler (laser off).</summary>
    private static async Task<DesignCanvasViewModel> MinimalLink()
    {
        var templates = TestPdkLoader.LoadAllTemplates();
        var canvas = new DesignCanvasViewModel();
        Component Place(string name, double x)
        {
            var template = templates.First(t => t.Name == name && t.PdkSource == "Demo PDK");
            var component = ComponentTemplates.CreateFromTemplate(template, x, 0);
            canvas.AddComponent(component, name, template.PdkSource);
            return component;
        }

        var input = Place("Grating Coupler", 0);
        var waveguide = Place("Straight Waveguide 100µm", 300);
        var output = Place("Grating Coupler", 700);
        canvas.Components.First(c => c.Component == output).LaserConfig!.IsEnabled = false;
        canvas.ConnectPins(input.PhysicalPins.First(p => p.Name == "waveguide"), waveguide.PhysicalPins.First(p => p.Name == "a0"));
        canvas.ConnectPins(waveguide.PhysicalPins.First(p => p.Name == "b0"), output.PhysicalPins.First(p => p.Name == "waveguide"));
        await canvas.RecalculateRoutesAsync();
        return canvas;
    }
}
