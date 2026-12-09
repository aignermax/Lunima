using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Canvas;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

public class NoiseBudgetJourneyTests
{
    [AvaloniaFact]
    public async Task RegisteredToolsPreserveConfiguredLoadedDesignNoiseReportAfterReopen()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        session.Catalog.Contains("noise_budget").ShouldBeTrue();
        session.Catalog.Contains("power_budget").ShouldBeTrue();
        var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        var path = Path.Combine(Path.GetTempPath(), $"noise-budget-{Guid.NewGuid():N}.lun");
        try
        {
            await Invoke("open_design", new { path = Path.Combine(directory, "Mach-Zehnder Interferometer.lun") });
            var canvas = session.Services.GetRequiredService<DesignCanvasViewModel>();
            var source = canvas.Components.Single(vm => vm.IsLightSource);
            await Invoke("set_light_source", new { id = source.Component.Identifier,
                enabled = true, wavelength_nm = 1550, power = 0.5, power_mw = 0.02 });
            await Invoke("simulate", new { });
            var before = await Invoke("noise_budget", new { bit_rate_hz = 10e9 });
            var outputs = JsonDocument.Parse(before).RootElement.GetProperty("outputs");
            outputs.GetArrayLength().ShouldBeGreaterThan(0);
            outputs.EnumerateArray().ShouldContain(o => o.GetProperty("budget").GetProperty("mark_power_watts").GetDouble() > 0);
            await Invoke("save_design", new { path });
            await Invoke("new_design", new { });
            await Invoke("open_design", new { path });
            await Invoke("simulate", new { });
            var after = await Invoke("noise_budget", new { bit_rate_hz = 10e9 });
            after.ShouldBe(before);
        }
        finally { if (File.Exists(path)) File.Delete(path); }

        async Task<string> Invoke(string name, object arguments)
        {
            var result = await session.Catalog.InvokeAsync(name, JsonSerializer.SerializeToElement(arguments));
            result.IsError.ShouldBeFalse($"{name}: {result.Content[0].Text}");
            return result.Content[0].Text!;
        }
    }
}
