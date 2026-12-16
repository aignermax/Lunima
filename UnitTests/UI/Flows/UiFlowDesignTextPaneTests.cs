using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvaloniaEdit;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views;
using Shouldly;
using UnitTests.Integration;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// The code-view story through the real window: open the pane from the toolbar, retype a
/// coordinate in the design text, press Ctrl+Enter and the part moves on the canvas as one
/// undo step. Screenshots land in <c>docs/pr-media/issue-1861/</c> with <c>UI_SHOT_DIR</c> +
/// <c>CAP_UPDATE_PR_MEDIA=1</c>.
/// </summary>
[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowDesignTextPaneTests
{
    private const string Splitter = "mzi_splitter";
    private const int CaptureAttempts = 3;

    [AvaloniaFact]
    public async Task ToolbarToggle_EditCoordinate_CtrlEnter_MovesTheComponent()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var shots = ShotDirectory();
        var example = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun");
        (await vm.FileOperations.LoadDesignFromPathAsync(example)).ShouldBeTrue();
        vm.DesignText.TypingDelay = TimeSpan.Zero;
        UiInput.RunJobs();

        var toggle = UiInput.Descendants<ToggleButton>(win).Single(b => b.Name == "DesignTextToggle");
        UiInput.Click(win, toggle);
        vm.DesignText.IsOpen.ShouldBeTrue("the toolbar button opens the code pane");
        var editor = UiInput.Descendants<TextEditor>(win).Single(e => e.Name == "DesignTextEditor");
        editor.IsEffectivelyVisible.ShouldBeTrue();
        editor.Text.ShouldContain("mzi_splitter: {x: 260, y: 472.5, rotation: 0}");
        ShowCanvasBesidePane(win, vm);
        Capture(win, shots, "01-code-pane-yaml.png");

        var undoCount = vm.CommandManager.UndoCount;
        SelectValue(editor, "mzi_splitter: {x: ", "260");
        UiInput.TypeText(win, "300");
        vm.DesignText.HasUnappliedEdits.ShouldBeTrue("typed text reaches the view model");
        UiInput.PressKey(win, Key.Enter, RawInputModifiers.Control);

        var splitter = vm.Canvas.Components.Single(c => c.Component.Identifier == Splitter);
        splitter.X.ShouldBe(300, $"Ctrl+Enter applies the text (status '{vm.DesignText.StatusText}')");
        vm.CommandManager.UndoCount.ShouldBe(undoCount + 1, "the edit is one undo step");
        editor.Text.ShouldContain("mzi_splitter: {x: 300, y: 472.5", customMessage: "Ctrl+Enter applies instead of inserting a line break");
        ShowCanvasBesidePane(win, vm);
        Capture(win, shots, "02-applied-move.png");

        SelectValue(editor, "mzi_splitter: {x: ", "300");
        UiInput.TypeText(win, "oops");
        vm.DesignText.Diagnostics.ShouldContain(d => d.IsError);
        UiInput.PressKey(win, Key.Enter, RawInputModifiers.Control);
        splitter.X.ShouldBe(300, "an invalid text leaves the canvas untouched");
        Capture(win, shots, "03-inline-error.png");

        await ShowGeneratedTab(vm, win, DesignTextPaneViewModel.GdsFactoryTab, "gdsfactory");
        Capture(win, shots, "04-gdsfactory-tab.png");
        await ShowGeneratedTab(vm, win, DesignTextPaneViewModel.NazcaTab, "nazca");
        Capture(win, shots, "05-nazca-tab.png");

        UiInput.PressKey(win, Key.Escape);
        win.Focus();
        UiInput.PressKey(win, Key.Y, RawInputModifiers.Control | RawInputModifiers.Shift);
        vm.DesignText.IsOpen.ShouldBeFalse("Ctrl+Shift+Y closes the pane again");
    }

    private static async Task ShowGeneratedTab(CAP.Avalonia.ViewModels.MainViewModel vm, MainWindow win, int tab, string expected)
    {
        vm.DesignText.SelectedTabIndex = tab;
        await vm.DesignText.RegenerateCodeNowAsync();
        UiInput.RunJobs();
        var text = tab == DesignTextPaneViewModel.NazcaTab ? vm.DesignText.NazcaText : vm.DesignText.GdsFactoryText;
        text.ShouldContain(expected);
        var name = tab == DesignTextPaneViewModel.NazcaTab ? "NazcaCodeEditor" : "GdsFactoryCodeEditor";
        var editor = UiInput.Descendants<TextEditor>(win).Single(e => e.Name == name);
        editor.IsReadOnly.ShouldBeTrue();
        editor.Text.ShouldBe(text);
    }

    private static void SelectValue(TextEditor editor, string prefix, string value)
    {
        editor.TextArea.Focus();
        var start = editor.Text.IndexOf(prefix + value, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{prefix}{value}' is in the text");
        editor.Select(start + prefix.Length, value.Length);
        UiInput.RunJobs();
    }

    private static void ShowCanvasBesidePane(MainWindow win, CAP.Avalonia.ViewModels.MainViewModel vm)
    {
        UiInput.RunJobs();
        ShowcaseCircuit.SetView(win, vm, (-50, 250, 1500, 650));
        UiInput.RunJobs();
    }

    private static string? ShotDirectory()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return null;
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1861");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Capture(MainWindow window, string? directory, string name)
    {
        if (directory == null)
            return;
        ScreenshotArtifacts.SettleAnimations();
        WriteableBitmap? bitmap = null;
        for (int attempt = 0; attempt < CaptureAttempts; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var frame = window.CaptureRenderedFrame();
            if (frame == null)
                continue;
            bitmap?.Dispose();
            bitmap = frame;
        }
        bitmap.ShouldNotBeNull($"no frame captured for {name}");
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(directory, name));
    }
}
