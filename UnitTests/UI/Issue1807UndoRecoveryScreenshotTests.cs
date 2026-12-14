using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.UI;

[Collection("LocalizationSingleton")]
public sealed class Issue1807UndoRecoveryScreenshotTests
{
    [AvaloniaFact]
    public async Task FailedUndo_ShowsRecoveryMessageAndAllowsNextUndo()
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR")
            ?? Path.Combine(Path.GetTempPath(), "lunima-issue-1807");
        Directory.CreateDirectory(directory);
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        using var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.Home.IsHomeVisible = false;
        var core = TestComponentFactory.CreateBasicComponent();
        core.Identifier = "Recovered component";
        core.PhysicalX = 200;
        core.PhysicalY = 200;
        var component = vm.Canvas.AddComponent(core);
        vm.CommandManager.ExecuteCommand(new DeleteComponentCommand(vm.Canvas, component));
        vm.CommandManager.ExecuteCommand(new BrokenUndo());
        var window = new Window { Width = 1920, Height = 900, Content = new MainShellView { DataContext = vm } };
        var manifest = new List<object>();
        window.Show();
        try
        {
            Capture("01-before-undo.png", "The undo history contains a failed crossing edit above an earlier component deletion.");
            await vm.UndoCommand.ExecuteAsync(null);
            vm.StatusText.ShouldContain("Step skipped");
            vm.StatusText.ShouldNotContain("dictionary");
            vm.CommandManager.CanUndo.ShouldBeTrue();
            Capture("02-undo-skipped.png", "The status bar explains the skipped step and that earlier undo steps remain available.");
            await vm.UndoCommand.ExecuteAsync(null);
            vm.Canvas.Components.ShouldContain(item => item.Component == component.Component);
            Capture("03-earlier-step-restored.png", "Undo restores the component from the earlier step.");
            ScreenshotArtifacts.WriteText(Path.Combine(directory, "manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage(language);
        }

        void Capture(string file, string caption)
        {
            ScreenshotArtifacts.SettleAnimations();
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull();
            ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file));
            manifest.Add(new { file, caption });
        }
    }

    private sealed class BrokenUndo : IUndoableCommand
    {
        public string Description => "Delete Waveguide Crossing";
        public void Execute() { }
        public void Undo() => throw new KeyNotFoundException("stale wire id");
    }
}
