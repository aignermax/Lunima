using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.Views.Panels;
using Shouldly;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using UnitTests.Analysis.FabCheck;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.UI;

/// <summary>Developer evidence of the cascade check: fail, pass, selection, languages, unsupported, help and busy states.</summary>
[Trait("Category", "UiScreenshots")]
public sealed class FabCheckScreenshotTests
{
    private const int Width = 1280;

    [AvaloniaFact]
    public async Task CaptureCascadeCheckStates()
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var manifest = new List<object>();
        LocalizationService.Instance.SetLanguage("en");
        await using var session = HeadlessAgentSession.Create(TextWriter.Null,
            services => services.AddSingleton(Mock.Of<IFileDialogService>()));
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(examples, "Logic Gate Full Adder.lun"));
        var dock = session.Main.BottomPanel.Analysis;
        dock.Open(AnalysisDockTab.FabCheck);
        var vm = dock.FabCheck;
        dock.SetDockHeight(300);
        Capture(new AnalysisDockPanel { DataContext = session.Main }, "01-ready.png",
            "Before the first run: the plain-language question, labelled inputs and what to do next.", Width, 420);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeTrue(vm.Status);
        await File.WriteAllTextAsync(Path.Combine(directory, "full-adder-report.json"), vm.ReportJson!);
        dock.SetDockHeight(580);
        Capture(new AnalysisDockPanel { DataContext = session.Main }, "02-full-adder-fail.png",
            "Full Adder: the verdict says it fails after the first gate; the chart shows where 0 and 1 mix up.", Width, 780);
        dock.SetDockHeight(300);
        Capture(new AnalysisDockPanel { DataContext = session.Main }, "03-full-adder-dock-300.png",
            "At a 300 px dock the verdict and chart lead; the table scrolls below.", Width, 420);
        vm.SelectOutputCommand.Execute("H2N2.Y");
        Capture(new FabCheckPanel { DataContext = vm }, "04-selected-output.png",
            "Selecting an output rings it in the chart and selects its gate on the canvas.", Width, 640);
        vm.SelectedRow = null;

        foreach (var language in new[] { "de", "es", "ja", "zh-Hans" })
        {
            LocalizationService.Instance.SetLanguage(language);
            Capture(new FabCheckPanel { DataContext = vm }, $"05-full-adder-{language}.png",
                $"Cascade check verdict, chart and table labels in {language}.", Width, 600);
        }
        LocalizationService.Instance.SetLanguage("en");

        await using var passing = new FabCheckViewModel();
        passing.Configure(PassingCanvas());
        await passing.RunCommand.ExecuteAsync(null);
        passing.Verdict!.Passed.ShouldBeTrue(passing.Status);
        Capture(new FabCheckPanel { DataContext = passing }, "06-pass.png",
            "A passing design: margins shrink with depth but stay above the 0 dB threshold.", Width, 600);

        var canvas = FabCheckViewModelTests.Canvas();
        ((CAP_Core.Components.Core.ComponentGroup)canvas.Components[0].Component).TruthTablePinAssignment!.IsRegister = true;
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeFalse();
        Capture(new FabCheckPanel { DataContext = vm }, "07-unsupported.png",
            "Registers require a different model; no previous verdict remains.", Width, 260);
        Capture(new Border { Padding = new Avalonia.Thickness(20), Child = new FabCheckHelp() }, "08-help.png",
            "The help: three short sentences and the attenuating pulse.", 460, 330);

        var runner = new FabCheckViewModelTests.DelayedRunner();
        await using var busy = new FabCheckViewModel(runner: runner);
        busy.Configure(FabCheckViewModelTests.Canvas());
        var running = busy.RunCommand.ExecuteAsync(null);
        Capture(new FabCheckPanel { DataContext = busy }, "09-busy-cancel.png",
            "A running check shows progress and an available Cancel action.", Width, 260);
        busy.CancelCommand.Execute(null);
        runner.Release.SetResult();
        await running;
        Capture(new FabCheckPanel { DataContext = busy }, "10-cancelled.png",
            "Cancellation clears the result and leaves no exportable verdict.", Width, 260);
        await File.WriteAllTextAsync(Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

        void Capture(Control view, string file, string caption, int width, int height)
        {
            var window = new Window { Width = width, Height = height, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                using var bitmap = window.CaptureRenderedFrame();
                bitmap.ShouldNotBeNull();
                bitmap.Save(Path.Combine(directory, file));
                new FileInfo(Path.Combine(directory, file)).Length.ShouldBeGreaterThan(3000);
                manifest.Add(new { file, caption });
            }
            finally { window.Close(); }
        }
    }

    /// <summary>A four-gate chain and a two-gate chain whose margins shrink with depth but never cross 0 dB.</summary>
    private static DesignCanvasViewModel PassingCanvas()
    {
        var canvas = new DesignCanvasViewModel();
        var chain = new[] { Gate("A1", 0.85), Gate("A2", 0.85), Gate("A3", 0.85), Gate("A4", 0.85) };
        var shortChain = new[] { Gate("B1", 0.9), Gate("B2", 0.9) };
        foreach (var gate in chain.Concat(shortChain)) canvas.Components.Add(new ComponentViewModel(gate));
        for (var i = 1; i < chain.Length; i++) canvas.ConnectionManager.AddExistingConnection(Wire(chain[i - 1], chain[i]));
        canvas.ConnectionManager.AddExistingConnection(Wire(shortChain[0], shortChain[1]));
        return canvas;
    }
}
