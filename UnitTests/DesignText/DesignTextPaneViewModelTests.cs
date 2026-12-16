using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.DesignText;
using Shouldly;
using Xunit;
using static UnitTests.DesignText.DesignTextTestDesigns;

namespace UnitTests.DesignText;

/// <summary>
/// The code pane: generated code comes off the UI thread, canvas edits rewrite the text unless
/// the user has unapplied edits, typing is checked live and Apply goes through the history.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignTextPaneViewModelTests
{
    [AvaloniaFact]
    public async Task Generation_RunsOffTheUiThread_WhileTheUiStaysFree()
    {
        var vm = await LoadExampleAsync();
        bool? ranOnUiThread = null;
        using var release = new ManualResetEventSlim();
        var pane = new DesignTextPaneViewModel(ApplierOf(vm), new DesignTextGenerators(
            PrepareGdsFactory: () => () =>
            {
                ranOnUiThread = Dispatcher.UIThread.CheckAccess();
                release.Wait(TimeSpan.FromSeconds(10));
                return "import gdsfactory as gf";
            },
            PrepareNazca: () => () => "import nazca as nd"));
        pane.IsOpen = true;

        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
        var generation = pane.RegenerateCodeNowAsync();

        generation.IsCompleted.ShouldBeFalse("the export must not run on (and block) the UI thread");
        pane.IsGenerating.ShouldBeTrue("a visible busy state while the export runs");
        release.Set();
        await generation;
        ranOnUiThread.ShouldBe(false);
        pane.IsGenerating.ShouldBeFalse();
        pane.GdsFactoryText.ShouldBe("import gdsfactory as gf");
    }

    [AvaloniaFact]
    public async Task RealExporters_FillTheReadOnlyTabs()
    {
        var vm = await LoadExampleAsync();
        var pane = vm.DesignText;
        pane.IsOpen = true;

        pane.SelectedTabIndex = DesignTextPaneViewModel.NazcaTab;
        await pane.RegenerateCodeNowAsync();
        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
        await pane.RegenerateCodeNowAsync();

        pane.NazcaText.ShouldContain("import nazca");
        pane.GdsFactoryText.ShouldContain("gdsfactory");
        pane.IsOpen = false;
    }

    [AvaloniaFact]
    public async Task CanvasEdit_RewritesTheText_WhenThereAreNoUnappliedEdits()
    {
        var vm = await LoadExampleAsync();
        var pane = OpenPane(vm);
        var before = pane.YamlText;

        MoveSplitter(vm, 40);

        pane.YamlText.ShouldNotBe(before);
        pane.YamlText.ShouldContain("mzi_splitter: {x: 300,");
        pane.IsDesignChangedBannerVisible.ShouldBeFalse();
        pane.IsOpen = false;
    }

    [AvaloniaFact]
    public async Task CanvasEdit_KeepsUnappliedEdits_AndOffersAReload()
    {
        var vm = await LoadExampleAsync();
        var pane = OpenPane(vm);
        var edited = pane.YamlText + "# my note\n";
        pane.YamlText = edited;
        pane.HasUnappliedEdits.ShouldBeTrue();

        MoveSplitter(vm, 40);

        pane.YamlText.ShouldBe(edited, "the user's edits are never overwritten silently");
        pane.IsDesignChangedBannerVisible.ShouldBeTrue();
        pane.ReloadTextCommand.Execute(null);
        pane.YamlText.ShouldContain("mzi_splitter: {x: 300,");
        pane.HasUnappliedEdits.ShouldBeFalse();
        pane.IsDesignChangedBannerVisible.ShouldBeFalse();
        pane.IsOpen = false;
    }

    [AvaloniaFact]
    public async Task Typing_ShowsErrorsWithLines_AndApplyIsOneUndoStep()
    {
        var vm = await LoadExampleAsync();
        var pane = OpenPane(vm);
        var original = pane.YamlText;

        pane.YamlText = original.Replace("mzi_splitter: {x: 260,", "mzi_splitter: {x: abc,");
        pane.Diagnostics.ShouldContain(d => d.IsError && d.Line > 0);
        pane.Apply();
        vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter").X.ShouldBe(260, "invalid text never moves anything");

        var undoCount = vm.CommandManager.UndoCount;
        pane.YamlText = original.Replace("mzi_splitter: {x: 260,", "mzi_splitter: {x: 275.5,");
        pane.StatusText.ShouldNotBeNullOrEmpty();
        pane.Apply();

        vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter").X.ShouldBe(275.5);
        vm.CommandManager.UndoCount.ShouldBe(undoCount + 1);
        pane.HasUnappliedEdits.ShouldBeFalse("after applying, the text is the design again");
        pane.IsOpen = false;
    }

    private static DesignTextPaneViewModel OpenPane(CAP.Avalonia.ViewModels.MainViewModel vm)
    {
        var pane = vm.DesignText;
        pane.DesignChangeDelay = TimeSpan.Zero;
        pane.TypingDelay = TimeSpan.Zero;
        pane.IsOpen = true;
        return pane;
    }

    private static void MoveSplitter(CAP.Avalonia.ViewModels.MainViewModel vm, double dx)
    {
        var splitter = vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter");
        vm.CommandManager.ExecuteCommand(new MoveComponentCommand(vm.Canvas, splitter, splitter.X, splitter.Y, splitter.X + dx, splitter.Y));
        Dispatcher.UIThread.RunJobs();
    }
}
