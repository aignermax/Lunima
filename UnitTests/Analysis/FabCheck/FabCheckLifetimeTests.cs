using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP.Avalonia.ViewModels.Canvas;
using Shouldly;
using Xunit;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.FabCheck;

public sealed class FabCheckLifetimeTests
{
    [AvaloniaTheory]
    [InlineData("commit")]
    [InlineData("retire")]
    [InlineData("edit")]
    public async Task CompletedVerdictIsWithdrawnWhenDocumentChanges(string change)
    {
        var canvas = FabCheckViewModelTests.Canvas();
        await using var vm = new FabCheckViewModel();
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeTrue(vm.Status);
        switch (change)
        {
            case "commit":
                await using (var operation = canvas.Document.CaptureOperation())
                    operation.TryCommitAndAdvance(() => { }).ShouldBeTrue();
                break;
            case "retire": await canvas.Document.RetireAsync(); break;
            case "edit": canvas.Components[0].X += 1; break;
        }
        vm.HasResult.ShouldBeFalse();
        vm.ReportJson.ShouldBeNull();
        vm.Rows.ShouldBeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("1.5", "1", "1", "1")]
    [InlineData("0", "1", "1", "1")]
    [InlineData("1550", "NaN", "1", "1")]
    [InlineData("1550", "1", "-1", "1")]
    [InlineData("1550", "1", "1", "0")]
    public async Task InvalidInputsNeverPublish(string wavelength, string input, string bias, string reference)
    {
        await using var vm = new FabCheckViewModel { Wavelength = wavelength, InputPower = input,
            BiasPower = bias, ReferencePower = reference };
        vm.Configure(FabCheckViewModelTests.Canvas());
        await vm.RunCommand.ExecuteAsync(null);
        vm.Status.ShouldBe(LocalizationService.Instance.Translate("FabCheck.Invalid"));
        vm.HasResult.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task MoreThan64CombinationsGivesActionableCoverageError()
    {
        var canvas = new DesignCanvasViewModel();
        for (var index = 0; index < 7; index++) canvas.Components.Add(new ComponentViewModel(Gate($"G{index}", 1)));
        await using var vm = new FabCheckViewModel();
        vm.Configure(canvas);
        await vm.RunCommand.ExecuteAsync(null);
        vm.HasResult.ShouldBeFalse();
        vm.Status.ShouldContain("64");
    }

    [AvaloniaFact]
    public async Task LanguageSwitchTranslatesVerdictWithoutChangingExportedEvidence()
    {
        var localization = LocalizationService.Instance;
        var previous = localization.ActiveLanguageCode;
        try
        {
            await using var vm = new FabCheckViewModel();
            vm.Configure(FabCheckViewModelTests.Canvas());
            await vm.RunCommand.ExecuteAsync(null);
            var json = vm.ReportJson;
            foreach (var language in new[] { "en", "de", "es", "ja", "zh-Hans" })
            {
                localization.SetLanguage(language);
                vm.Status.ShouldBe(localization.Translate("FabCheck.Pass"));
                vm.ReportJson.ShouldBe(json);
                vm.Verdict!.Coverage.ShouldContain("64");
            }
        }
        finally { localization.SetLanguage(previous); }
    }
}
