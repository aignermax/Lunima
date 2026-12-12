using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.Views.Panels;
using Shouldly;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using UnitTests.Analysis.FabCheck;

namespace UnitTests.UI;

/// <summary>Developer evidence of the dock, report, unsupported, help and cancellable busy states.</summary>
[Trait("Category", "UiScreenshots")]
public sealed class FabCheckScreenshotTests
{
    [AvaloniaFact]
    public async Task CaptureFabCheckStates()
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var manifest = new List<object>();
        await using var session = HeadlessAgentSession.Create(TextWriter.Null,
            services => services.AddSingleton(Mock.Of<IFileDialogService>()));
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(examples, "Logic Gate Full Adder.lun"));
        var dock = session.Main.BottomPanel.Analysis;
        dock.Open(AnalysisDockTab.FabCheck);
        dock.SetDockHeight(580);
        var vm = dock.FabCheck;
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeTrue(vm.Status);
        await File.WriteAllTextAsync(Path.Combine(directory, "full-adder-report.json"), vm.ReportJson!);
        Capture(new AnalysisDockPanel { DataContext = session.Main }, "01-full-adder.png",
            "The Full Adder report identifies the first failing depth and weakest output.", 1280, 780);

        foreach (var language in new[] { "de", "es", "ja", "zh-Hans" })
        {
            LocalizationService.Instance.SetLanguage(language);
            Capture(new FabCheckPanel { DataContext = vm }, $"02-inputs-{language}.png",
                $"Fab-Check inputs and report labels in {language}.", 1280, 600);
        }
        LocalizationService.Instance.SetLanguage("en");
        var canvas = FabCheckViewModelTests.Canvas();
        ((CAP_Core.Components.Core.ComponentGroup)canvas.Components[0].Component).TruthTablePinAssignment!.IsRegister = true;
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeFalse();
        Capture(new FabCheckPanel { DataContext = vm }, "03-unsupported.png",
            "Registers require a different model; no previous verdict remains.", 1280, 320);
        Capture(new Border { Padding = new Avalonia.Thickness(20), Child = new FabCheckHelp() }, "04-help.png",
            "The help illustrates attenuation and explains the passive assumptions.", 460, 300);

        var runner = new FabCheckViewModelTests.DelayedRunner();
        await using var busy = new FabCheckViewModel(runner: runner);
        busy.Configure(FabCheckViewModelTests.Canvas());
        var running = busy.RunCommand.ExecuteAsync(null);
        Capture(new FabCheckPanel { DataContext = busy }, "05-busy-cancel.png",
            "A running check shows progress and an available Cancel action.", 1280, 320);
        busy.CancelCommand.Execute(null);
        runner.Release.SetResult();
        await running;
        Capture(new FabCheckPanel { DataContext = busy }, "06-cancelled.png",
            "Cancellation clears the result and leaves no exportable verdict.", 1280, 320);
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
}
