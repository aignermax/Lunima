using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP.Avalonia.Views.Panels;
using CAP.Avalonia.Views.Shell;
using Moq;
using Shouldly;

namespace UnitTests.Integration;

/// <summary>Desktop commands, shipped design, registered tool and actual JSON file together.</summary>
public sealed class FabCheckAcceptanceTests
{
    [AvaloniaFact]
    public async Task FullAdderDesktopReportAndExportMatchRegisteredToolCompletely()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fab-check-{Guid.NewGuid():N}.json");
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), "json", "JSON|*.json"))
            .ReturnsAsync(path);
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        using var dialogs = new ShellFileDialogBindings(files.Object, session.Main.FileOperations,
            session.Main.GdsFactoryExport, session.Main.LeftPanel, session.Main.GdsImport,
            session.Main.RightPanel, session.Main.BottomPanel);
        try
        {
            var directory = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
            await session.OpenDesignAsync(Path.Combine(directory, "Logic Gate Full Adder.lun"));
            var dock = session.Main.BottomPanel.Analysis;
            var view = new AnalysisDockPanel { DataContext = session.Main };
            var window = new Window { Width = 1280, Height = 800, Content = view };
            window.Show();
            try
            {
                // The cascade check is a regular Analysis tab of the Logic workspace: one click on its header.
                session.Main.WorkspaceSwitch.SelectCommand.Execute(Workspace.Logic);
                dock.IsVisible = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var tab = view.GetVisualDescendants().OfType<TabItem>().Single(t => t.Content is FabCheckPanel);
                tab.IsEffectivelyVisible.ShouldBeTrue();
                tab.IsSelected = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                dock.SelectedTabIndex.ShouldBe((int)AnalysisDockTab.FabCheck);
                dock.Tabs.FabCheck.ShouldBeTrue();
                view.GetVisualDescendants().OfType<FabCheckPanel>().ShouldContain(p => p.DataContext == dock.FabCheck);
                var vm = dock.FabCheck;
                vm.Wavelength = "1550";
                vm.InputPower = vm.BiasPower = vm.ReferencePower = "1";
                var running = vm.RunCommand.ExecuteAsync(null);
                running.IsCompleted.ShouldBeFalse();
                vm.IsBusy.ShouldBeTrue();
                await running.WaitAsync(TimeSpan.FromSeconds(60));
                vm.HasResult.ShouldBeTrue(vm.Status);
                var tool = await session.Catalog.InvokeAsync("cascade_check", JsonSerializer.SerializeToElement(new
                { wavelength_nm = 1550, input_power_mw = 1, bias_power_mw = 1, reference_power_mw = 1 }));
                tool.IsError.ShouldBeFalse(tool.Content[0].Text);
                JsonNode.DeepEquals(JsonNode.Parse(vm.ReportJson!), JsonNode.Parse(tool.Content[0].Text!)).ShouldBeTrue();
                using var report = JsonDocument.Parse(vm.ReportJson!);
                report.RootElement.GetProperty("first_failure_depth").GetProperty("value").GetInt32().ShouldBe(1);
                report.RootElement.GetProperty("weakest_output").GetProperty("gate_id").GetString().ShouldBe("H2N2");
                report.RootElement.GetProperty("weakest_output").GetProperty("pin_name").GetString().ShouldBe("Y");
                report.RootElement.GetProperty("weakest_margin_db").GetProperty("value").GetDouble()
                    .ShouldBe(-9.997322188975623, 1e-9);
                report.RootElement.GetProperty("evaluated_combinations").GetProperty("value").GetInt32().ShouldBe(8);
                report.RootElement.GetProperty("exhaustive").GetBoolean().ShouldBeTrue();
                vm.Assumptions.ShouldContain("[generic]");
                await vm.ExportCommand.ExecuteAsync(null);
                vm.Status.ShouldBe("Fails");
                vm.Verdict!.Headline.ShouldBe("Fails after the first gate");
                vm.Verdict.Detail.ShouldContain($"at H2N2.Y (depth 5) a logical 0 arrives {10.0.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} dB above the threshold");
                vm.Chart!.FirstFailureDepth.ShouldBe(1);
                vm.Chart.WeakestOutput.ShouldBe("H2N2.Y");
                vm.ExportStatus.ShouldBe("JSON exported.");
                var exported = await File.ReadAllTextAsync(path);
                JsonNode.DeepEquals(JsonNode.Parse(exported), JsonNode.Parse(tool.Content[0].Text!)).ShouldBeTrue();
                files.VerifyAll();
                session.Main.Canvas.Document.Invalidate();
                vm.HasResult.ShouldBeFalse();
                vm.ReportJson.ShouldBeNull();
                vm.ExportCommand.CanExecute(null).ShouldBeFalse();
            }
            finally { window.Close(); }
        }
        finally { File.Delete(path); }
    }
}
