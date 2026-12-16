using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Process;
using CAP.Avalonia.Views;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// File → New opens the design at once and asks for the fabrication process in a card on the
/// canvas: the card stays in view while the user pans, and a click on a process applies it.
/// </summary>
[Collection("LocalizationSingleton")]
public class UiFlowInlineProcessPromptTests
{
    private const double PanDistancePx = 4000;

    [AvaloniaFact]
    public async Task NewProject_ShowsTheProcessCardOnTheCanvas_AndAClickAppliesTheProcess()
    {
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
        using var vm = MainViewModelTestHelper.CreateMainViewModel();
        var window = ShowcaseCircuit.BootMainWindow(vm, 1440, 900);
        try
        {
            vm.UseInlineProcessPrompt = true;
            await vm.NewProjectCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DieProcessPromptCard");
            card.IsEffectivelyVisible.ShouldBeTrue();
            DieFlowShots.Capture(window, Shots(), "01-new-design-process-card.png");

            vm.Canvas.PanX += PanDistancePx;
            vm.Canvas.PanY -= PanDistancePx;
            Dispatcher.UIThread.RunJobs();
            card.IsEffectivelyVisible.ShouldBeTrue("the card lives in view space, not on the panned canvas");

            var choice = card.GetVisualDescendants().OfType<Border>()
                .First(b => b.DataContext is ProcessChoiceItem { IsPlayground: false });
            var chosen = ((ProcessChoiceItem)choice.DataContext!).Selection;
            UiInput.Click(window, choice);
            Dispatcher.UIThread.RunJobs();

            window.IsVisible.ShouldBeTrue("confirming inline must not close the main window");
            card.IsVisible.ShouldBeFalse();
            vm.FileOperations.ActiveProcess.ShouldNotBeNull().DisplayName.ShouldBe(chosen.DisplayName);
            DieFlowShots.Capture(window, Shots(), "02-process-applied.png");
        }
        finally
        {
            window.Close();
        }
    }

    private static string? Shots()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return null;
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("inline-process-prompt");
        Directory.CreateDirectory(dir);
        return dir;
    }
}
