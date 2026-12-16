using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.DesignText;
using CAP_Core.DesignText;
using Shouldly;
using Xunit;
using static UnitTests.DesignText.DesignTextTestDesigns;

namespace UnitTests.DesignText;

/// <summary>
/// Guards from the PR review: moves are checked against the final layout, a throwing step rolls
/// the whole apply back, auto-apply keeps the user's text, exports never show a torn read and
/// closing the pane stops its background work.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignTextReviewFixTests
{
    private const string Splitter = "mzi_splitter";

    [AvaloniaTheory]
    [InlineData(1e12, -1e12)]
    [InlineData(100, 490.5)]
    public async Task MoveOutsideTheChipOrOntoAnotherPart_IsALineNumberedError(double x, double y)
    {
        var vm = await LoadExampleAsync();
        var before = Document(vm);
        var undoCount = vm.CommandManager.UndoCount;
        var text = With(before, Splitter, i => i with { X = x, Y = y });

        var result = ApplierOf(vm).Apply(text);

        result.Applied.ShouldBeFalse();
        var error = result.Diagnostics.ShouldHaveSingleItem();
        error.MessageKey.ShouldBe(DesignTextMessages.NoRoom);
        text.Split('\n')[error.Line - 1].ShouldContain(Splitter + ": {x:");
        vm.CommandManager.UndoCount.ShouldBe(undoCount, "a refused apply leaves no history entry");
        vm.ShouldMatch(before, "a refused move is rolled back");
    }

    [AvaloniaFact]
    public async Task MoveOntoAnotherPart_IsReportedWhileTyping()
    {
        var vm = await LoadExampleAsync();

        var result = ApplierOf(vm).Check(With(Document(vm), Splitter, i => i with { X = 100, Y = 490.5 }));

        result.Diagnostics.ShouldContain(d => d.MessageKey == DesignTextMessages.NoRoom);
    }

    [AvaloniaFact]
    public async Task SwappingTwoParts_IsAllowed_WhenTheFinalLayoutIsValid()
    {
        var vm = await LoadExampleAsync();
        var doc = Document(vm);
        var bar = doc.Instances.Single(i => i.Name == "mzi_detector_bar");
        var cross = doc.Instances.Single(i => i.Name == "mzi_detector_cross");
        var swapped = doc with
        {
            Instances = doc.Instances.Select(i => i.Name == bar.Name ? i with { X = cross.X, Y = cross.Y }
                : i.Name == cross.Name ? i with { X = bar.X, Y = bar.Y } : i).ToList(),
        };

        var result = ApplierOf(vm).Apply(DesignTextWriter.Write(swapped));

        result.Diagnostics.ShouldBeEmpty(string.Join("; ", result.Diagnostics.Select(d => d.MessageKey)));
        result.Applied.ShouldBeTrue();
        vm.ShouldMatch(swapped, "both parts moved");
    }

    [AvaloniaFact]
    public void ThrowingStep_RollsBackTheExecutedSteps_AndLeavesNoHistory()
    {
        var commands = new CommandManager();
        var log = new List<string>();
        var steps = new IUndoableCommand[] { new Recording("a", log), new Recording("b", log), new Throwing() };

        var outcome = DesignTextTransaction.Run(commands, "Edit design text", steps, () => Array.Empty<DesignTextDiagnostic>());

        outcome.Applied.ShouldBeFalse();
        outcome.Error.ShouldBeOfType<InvalidOperationException>();
        log.ShouldBe(new[] { "do a", "do b", "undo b", "undo a" });
        commands.UndoCount.ShouldBe(0);
        commands.CanUndo.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void FailedLayoutCheck_RollsBack_AndLeavesNoHistory()
    {
        var commands = new CommandManager();
        var log = new List<string>();
        var problem = DesignTextDiagnostic.Error(3, DesignTextMessages.NoRoom, "x");

        var outcome = DesignTextTransaction.Run(commands, "Edit design text", new IUndoableCommand[] { new Recording("a", log) },
            () => new[] { problem });

        outcome.Applied.ShouldBeFalse();
        outcome.Problems.ShouldBe(new[] { problem });
        log.ShouldBe(new[] { "do a", "undo a" });
        commands.UndoCount.ShouldBe(0);
    }

    [AvaloniaFact]
    public void SuccessfulTransaction_IsOneUndoStep_ThatRedoes()
    {
        var commands = new CommandManager();
        var log = new List<string>();

        DesignTextTransaction.Run(commands, "Edit design text", new IUndoableCommand[] { new Recording("a", log), new Recording("b", log) },
            () => Array.Empty<DesignTextDiagnostic>()).Applied.ShouldBeTrue();
        commands.Undo();
        commands.Redo();

        commands.UndoCount.ShouldBe(1);
        log.ShouldBe(new[] { "do a", "do b", "undo b", "undo a", "do a", "do b" });
    }

    [AvaloniaFact]
    public async Task AutoApply_KeepsTheUsersText()
    {
        var vm = await LoadExampleAsync();
        var pane = vm.DesignText;
        pane.TypingDelay = TimeSpan.Zero;
        pane.DesignChangeDelay = TimeSpan.Zero;
        pane.IsOpen = true;
        pane.AutoApply = true;

        var typed = pane.YamlText.Replace("mzi_splitter: {x: 260,", "mzi_splitter: {x: 275,")
            .Replace("placements:", "# nudged by hand\nplacements:") + "# my note\n";
        pane.YamlText = typed;
        Dispatcher.UIThread.RunJobs();

        vm.Canvas.Components.Single(c => c.Component.Identifier == Splitter).X.ShouldBe(275);
        pane.YamlText.ShouldBe(typed, "auto-apply never rewrites what the user is typing");
        pane.HasUnappliedEdits.ShouldBeFalse();
        pane.IsOpen = false;
    }

    [AvaloniaFact]
    public async Task ExportOverlappingADesignChange_IsNotShown()
    {
        var vm = await LoadExampleAsync();
        using var release = new ManualResetEventSlim();
        var pane = PaneWith(vm, () => { release.Wait(TimeSpan.FromSeconds(10)); return "stale"; });
        pane.DesignChangeDelay = TimeSpan.FromMinutes(1);
        pane.IsOpen = true;
        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;

        var generation = pane.RegenerateCodeNowAsync();
        pane.NotifyDesignChanged();
        release.Set();
        await generation;

        pane.GdsFactoryText.ShouldNotBe("stale", "a read that overlapped a design change may be torn");
        pane.Dispose();
    }

    [AvaloniaFact]
    public async Task ExportThatThrows_IsRetried_WhateverTheException()
    {
        var vm = await LoadExampleAsync();
        var calls = 0;
        var pane = PaneWith(vm, () => ++calls == 1 ? throw new NullReferenceException("torn") : "import gdsfactory as gf");
        pane.IsOpen = true;
        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;

        await pane.RegenerateCodeNowAsync();

        pane.GdsFactoryText.ShouldBe("import gdsfactory as gf");
        pane.Dispose();
    }

    [AvaloniaFact]
    public async Task ClosingThePane_StopsTheRunningExport()
    {
        var vm = await LoadExampleAsync();
        using var release = new ManualResetEventSlim();
        var pane = PaneWith(vm, () => { release.Wait(TimeSpan.FromSeconds(10)); return "late"; });
        pane.IsOpen = true;
        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;

        var generation = pane.RegenerateCodeNowAsync();
        pane.IsOpen = false;
        pane.IsGenerating.ShouldBeFalse("closing stops the busy state");
        release.Set();
        await generation;

        pane.GdsFactoryText.ShouldBe("", "a closed pane shows no late result");
        pane.Dispose();
    }

    private static DesignTextPaneViewModel PaneWith(CAP.Avalonia.ViewModels.MainViewModel vm, Func<string> gdsFactory) =>
        new(ApplierOf(vm), new DesignTextGenerators(() => gdsFactory, () => () => "import nazca as nd"));

    private sealed class Recording(string name, List<string> log) : IUndoableCommand
    {
        public string Description => name;
        public void Execute() => log.Add("do " + name);
        public void Undo() => log.Add("undo " + name);
    }

    private sealed class Throwing : IUndoableCommand
    {
        public string Description => "throws";
        public void Execute() => throw new InvalidOperationException("boom");
        public void Undo() => throw new InvalidOperationException("never executed");
    }
}
