using System.Globalization;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Analysis.FabCheck;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using CAP_Core.Components.FormulaReading;
using Moq;
using Shouldly;
using Xunit;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.FabCheck;

public sealed class FabCheckViewModelTests
{
    public FabCheckViewModelTests() => CAP.Avalonia.Services.Localization.LocalizationService.Instance.SetLanguage("en");
    internal static DesignCanvasViewModel Canvas()
    {
        var canvas = new DesignCanvasViewModel();
        canvas.Components.Add(new ComponentViewModel(Gate("G", 1)));
        return canvas;
    }

    [AvaloniaFact]
    public async Task UnsupportedModelsAndInvalidInputReplacePreviousSuccess()
    {
        var canvas = Canvas();
        await using var vm = new FabCheckViewModel();
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeTrue(vm.Status);
        vm.InputPower = "-1";
        vm.HasResult.ShouldBeFalse();
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeFalse();
        vm.Status.ShouldContain("positive");
        vm.InputPower = "1";
        var gate = (CAP_Core.Components.Core.ComponentGroup)canvas.Components[0].Component;
        gate.TruthTablePinAssignment!.IsRegister = true;
        await vm.RunCommand.ExecuteAsync(null);
        vm.Status.ShouldBe(CAP.Avalonia.Services.Localization.LocalizationService.Instance.Translate("FabCheck.Registers"));
        vm.ReportJson.ShouldBeNull();
        gate.TruthTablePinAssignment.IsRegister = false;
        var component = gate.ChildComponents.Single();
        var input = component.PhysicalPins[0].LogicalPin.IDInFlow;
        component.WaveLengthToSMatrixMap[1550].NonLinearConnections.Add(
            (input, component.PhysicalPins[1].LogicalPin.IDOutFlow),
            new ConnectionFunction(_ => throw new Exception("Must not execute live model"), "PIN1", [input], false));
        await vm.RunCommand.ExecuteAsync(null);
        vm.Status.ShouldBe(CAP.Avalonia.Services.Localization.LocalizationService.Instance.Translate("FabCheck.Nonlinear"));
        vm.ReportJson.ShouldBeNull();
    }

    [AvaloniaTheory]
    [InlineData("cancel")]
    [InlineData("input")]
    [InlineData("document")]
    [InlineData("switch")]
    public async Task PendingWorkerCannotPublishAfterInvalidation(string change)
    {
        var runner = new DelayedRunner();
        var canvas = Canvas();
        await using var vm = new FabCheckViewModel(runner: runner);
        vm.Configure(canvas);
        var running = vm.RunCommand.ExecuteAsync(null);
        running.IsCompleted.ShouldBeFalse();
        vm.IsBusy.ShouldBeTrue();
        var responsive = false;
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => responsive = true);
        responsive.ShouldBeTrue();
        switch (change)
        {
            case "cancel": vm.CancelCommand.Execute(null); break;
            case "input": vm.BiasPower = "2"; break;
            case "document": canvas.Document.ReplaceDocument(); break;
            case "switch": vm.Configure(Canvas()); break;
        }
        runner.Release.SetResult();
        await running.WaitAsync(TimeSpan.FromSeconds(30));
        vm.HasResult.ShouldBeFalse();
        vm.ReportJson.ShouldBeNull();
        vm.Rows.ShouldBeEmpty();
        vm.IsBusy.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task ChangedDocumentWhilePickingFileDoesNotExportStaleReport()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fab-stale-{Guid.NewGuid():N}.json");
        var picker = new TaskCompletionSource<string?>();
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), "json", "JSON|*.json"))
            .Returns(picker.Task);
        var canvas = Canvas();
        await using var vm = new FabCheckViewModel(files.Object);
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        var exporting = vm.ExportCommand.ExecuteAsync(null);
        canvas.Document.Invalidate();
        picker.SetResult(path);
        await exporting;
        File.Exists(path).ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task ZeroPowerRetainsExplicitInfinityAndMissingClassesInPresentation()
    {
        await using var vm = new FabCheckViewModel { InputPower = "0" };
        vm.Configure(Canvas());
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeTrue(vm.Status);
        vm.ReportJson!.ShouldContain("negative_infinity");
        vm.ReportJson.ShouldContain("positive_infinity");
        vm.Rows.Single().Zero.ShouldBe("+∞");
        vm.Rows.Single().One.ShouldBe("−∞");
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550);
        var partial = await Run(snapshot, vectors: [snapshot.AllCombinations(2)[0]]);
        FabCheckMarginRow.From(partial.Outputs[0]).One.ShouldBe("Missing class");
    }

    [AvaloniaFact]
    public async Task TableMarginsShowOneDecimalWithAnExplicitSign()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 0.5)], [], 1550);
        var output = (await Run(snapshot)).Outputs[0];
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var row = FabCheckMarginRow.From(output);
            row.One.ShouldMatch(@"^[+\u2212]\d+\.\d$");
            double.Parse(row.One.Replace('\u2212', '-'), CultureInfo.InvariantCulture)
                .ShouldBe(output.One!.WorstMarginDb.Value, 0.05);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [AvaloniaFact]
    public async Task ResultCarriesVerdictAndChartAndRowSelectsItsGateOnTheCanvas()
    {
        var canvas = Canvas();
        await using var vm = new FabCheckViewModel();
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.Verdict!.Passed.ShouldBeTrue(vm.Status);
        vm.Chart!.Points.Single().Output.ShouldBe("G.Y");

        vm.SelectOutputCommand.Execute("G.Y");

        vm.SelectedRow.ShouldBe(vm.Rows.Single());
        canvas.SelectedComponent.ShouldBe(canvas.Components[0]);
        vm.HasResult.ShouldBeTrue("selecting a gate must not retire the verdict");
        vm.InputPower = "2";
        vm.Verdict.ShouldBeNull();
        vm.Chart.ShouldBeNull();
        vm.SelectedRow.ShouldBeNull();
    }

    [AvaloniaFact]
    public async Task ProblemStatesAreFlaggedUntilInputsChange()
    {
        await using var vm = new FabCheckViewModel { InputPower = "-1" };
        vm.Configure(Canvas());
        await vm.RunCommand.ExecuteAsync(null);
        vm.IsProblem.ShouldBeTrue();
        vm.InputPower = "1";
        vm.IsProblem.ShouldBeFalse();
        await vm.RunCommand.ExecuteAsync(null);
        vm.IsProblem.ShouldBeFalse();
        vm.Status.ShouldBe("Passes");
    }

    internal sealed class DelayedRunner : IFabCheckRunner
    {
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<FabCheckResult> RunAsync(PassiveLogicReportSnapshot snapshot, JsonElement arguments, CancellationToken token)
        {
            await Release.Task;
            return await new FabCheckRunner().RunAsync(snapshot, arguments, CancellationToken.None);
        }
    }
}
