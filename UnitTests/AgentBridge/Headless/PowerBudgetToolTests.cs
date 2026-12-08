using System.IO;
using System.Text.Json;
using CAP.Avalonia.Commands.Dies;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.ExternalPorts.LaserSpectrum;
using CAP_Core.LightCalculation.Photodetection;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

public class PowerBudgetToolTests
{
    [AvaloniaFact]
    public async Task ActiveDieSourceUsesConfiguredPowerWavelengthAndRejectsSpectralLinewidth()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(directory, "Mach-Zehnder Interferometer.lun"));
        var canvas = session.Services.GetRequiredService<DesignCanvasViewModel>();
        var source = canvas.Components.Single(vm => vm.IsLightSource).Component;
        new CreateDieCommand(canvas, new DieSpec("Empty die", null, 1000, 1000),
            new DieSpec("MZI die", null, 10000, 10000)).Execute();
        canvas.Surface.IsActive.ShouldBeTrue();
        canvas.Components.ShouldNotContain(vm => ReferenceEquals(vm.Component, source));
        var config = canvas.Surface.ViewModelFor(source).LaserConfig!;
        config.WavelengthNm = 1310;
        config.InputPower = 1;
        config.OutputPowerMw = 1;
        var baseline = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        baseline.IsError.ShouldBeFalse(baseline.Content[0].Text);
        var baselinePaths = JsonDocument.Parse(baseline.Content[0].Text!).RootElement.GetProperty("paths").EnumerateArray().ToArray();

        config.InputPower = 0.1;
        var result = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var paths = JsonDocument.Parse(result.Content[0].Text!).RootElement.GetProperty("paths").EnumerateArray().ToArray();
        paths.ShouldNotBeEmpty();
        paths.Length.ShouldBe(baselinePaths.Length);
        for (var index = 0; index < paths.Length; index++)
        {
            paths[index].GetProperty("wavelength_nm").GetInt32().ShouldBe(1310);
            paths[index].GetProperty("launch_power_dbm").GetDouble().ShouldBe(-10, 1e-10);
            paths[index].GetProperty("margin_db").GetDouble()
                .ShouldBe(baselinePaths[index].GetProperty("margin_db").GetDouble() - 10, 1e-10);
        }

        config.LineShape = LaserLineShape.Gaussian;
        config.LinewidthFwhmNm = 2;
        var spectral = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        spectral.IsError.ShouldBeTrue();
        spectral.Content[0].Text!.ShouldContain("requires monochromatic sources");
    }

    [AvaloniaFact]
    public async Task RegisteredToolReportsLoadedTwoChipletsLinkWithoutInventingADetector()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Catalog.Contains("power_budget").ShouldBeTrue();
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        var example = Path.Combine(directory, "Two Chiplets - Edge-Coupler Link.lun");
        await session.OpenDesignAsync(example);
        var task = session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        task.IsCompleted.ShouldBeFalse("path enumeration must yield the UI thread");
        var result = await task.WaitAsync(TimeSpan.FromSeconds(30));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        report.GetProperty("required_margin_db").GetDouble().ShouldBe(3);
        report.GetProperty("paths").GetArrayLength().ShouldBe(0);
        report.GetProperty("weakest_path").ValueKind.ShouldBe(JsonValueKind.Null);
        var link = report.GetProperty("link_breakdown").EnumerateArray().ShouldHaveSingleItem();
        link.GetProperty("contribution").GetProperty("kind").GetString().ShouldBe("chiplet_link");
        link.GetProperty("contribution").GetProperty("loss_db").GetDouble().ShouldBe(0, 1e-10);
    }

    [AvaloniaFact]
    public async Task LoadedMziReportsDetectorMarginsAndWeakestPath()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(directory, "Mach-Zehnder Interferometer.lun"));
        var result = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var report = JsonDocument.Parse(result.Content[0].Text!).RootElement;
        var paths = report.GetProperty("paths").EnumerateArray().ToArray();
        paths.ShouldNotBeEmpty();
        paths.Select(path => path.GetProperty("detector").GetString()).Distinct().Order()
            .ShouldBe(new[] { "mzi_detector_bar", "mzi_detector_cross" });
        foreach (var path in paths)
        {
            var loss = path.GetProperty("breakdown").EnumerateArray().Sum(line => line.GetProperty("loss_db").GetDouble());
            loss.ShouldBe(path.GetProperty("total_loss_db").GetDouble(), 1e-10);
            var received = path.GetProperty("received_power_dbm").GetDouble();
            received.ShouldBe(path.GetProperty("launch_power_dbm").GetDouble() - loss, 1e-10);
            path.GetProperty("margin_db").GetDouble().ShouldBe(received - path.GetProperty("sensitivity").GetProperty("sensitivityDbm").GetDouble(), 1e-10);
        }
        report.GetProperty("weakest_path").GetProperty("margin_db").GetDouble()
            .ShouldBe(paths.Min(path => path.GetProperty("margin_db").GetDouble()));
    }

    [AvaloniaFact]
    public async Task EmptyDesignHasActionableError()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await session.Catalog.InvokeAsync("new_design", JsonDocument.Parse("{}").RootElement);
        var result = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        result.IsError.ShouldBeTrue();
        result.Content[0].Text!.ShouldContain("No components");
    }

    [AvaloniaFact]
    public async Task InvalidArgumentsAreRejectedBeforeAnalysis()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        foreach (var json in new[] { "{\"minimum_transmission\":0}", "{\"minimum_transmission\":2}", "{\"required_margin_db\":\"3\"}" })
        {
            var result = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse(json).RootElement);
            result.IsError.ShouldBeTrue();
            result.Content[0].Text!.ShouldContain("must be");
        }
    }

    [AvaloniaFact]
    public async Task LoadedDetectorUsesItsPdkSensitivityAndQualification()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(directory, "Mach-Zehnder Interferometer.lun"));
        var canvas = session.Services.GetRequiredService<DesignCanvasViewModel>();
        var receiver = canvas.Components.Single(vm => vm.Component.Name == "mzi_detector_bar");
        var pdk = session.Main.LeftPanel.GetLoadedPdkDrafts().Single(draft => draft.Name == receiver.TemplatePdkSource);
        pdk.Process ??= new ProcessDefinition();
        pdk.Process.Photodetector = new PhotodetectorDescription(0.9, 8, -12, 25e9, 1e-9, 1550,
            "foundry", "Headless fixture receiver qualification");
        var result = await session.Catalog.InvokeAsync("power_budget", JsonDocument.Parse("{}").RootElement);
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        var paths = JsonDocument.Parse(result.Content[0].Text!).RootElement.GetProperty("paths").EnumerateArray();
        var receiverPaths = paths.Where(path => path.GetProperty("detector").GetString() == "mzi_detector_bar").ToArray();
        receiverPaths.ShouldNotBeEmpty();
        foreach (var path in receiverPaths)
        {
            var sensitivity = path.GetProperty("sensitivity");
            sensitivity.GetProperty("sensitivityDbm").GetDouble().ShouldBe(-12);
            sensitivity.GetProperty("provenance").GetString().ShouldBe("foundry");
            sensitivity.GetProperty("source").GetString().ShouldBe("Headless fixture receiver qualification");
            path.GetProperty("margin_db").GetDouble().ShouldBe(path.GetProperty("received_power_dbm").GetDouble() + 12, 1e-10);
        }
    }
}
