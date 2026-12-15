using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Process;
using CAP.Avalonia.Views.Panels;
using CAP.Avalonia.Views.Panels.WorkspaceRail;
using CAP.Avalonia.Views.Process;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.UI;

/// <summary>Real locked row, anchored choices, chiplet inputs and preselected new-design picker.</summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1781LockedPdkScreenshotTests
{
    [AvaloniaFact]
    public async Task LockedRow_KeyboardAndPointerRecovery_RenderAllMeaningfulStates()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root.GetFiles("*.sln").Length == 0) root = root.Parent!;
        var output = Path.Combine(root.FullName, "artifacts", "ui-screenshots", "issue-1781");
        Directory.CreateDirectory(output);
        var manifest = new List<object>();
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        await main.FileOperations.LoadDesignFromPathAsync(Path.Combine(root.FullName, "examples", "Mach-Zehnder Interferometer.lun"));
        main.LeftRail.ShowPdksCommand.Execute(null);
        var pane = new WorkspaceLibraryPane { DataContext = main };
        var window = new Window { Width = 390, Height = 820, Content = pane };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var row = main.LeftPanel.PdkManager.LoadedPdks.First(p => p.IsLockedByProcess);
            var entry = pane.GetVisualDescendants().OfType<Button>().Single(b =>
                ReferenceEquals(b.DataContext, row) && b.Classes.Contains("menuItem"));
            foreach (var language in new[] { "en", "de", "es", "ja", "zh-Hans" })
            {
                LocalizationService.Instance.SetLanguage(language);
                entry.BringIntoView();
                window.UpdateLayout();
                entry.IsEffectivelyVisible.ShouldBeTrue();
                entry.GetVisualDescendants().OfType<TextBlock>().ShouldContain(t => t.Text == row.LockedProcessCaption);
                ToolTip.GetTip(entry).ShouldBe(row.LockedProcessCaption);
                Capture(pane, $"locked-{language}", "The locked PDK shows its process and the current design process.");
                if (language == "en")
                {
                    entry.Focus();
                    window.KeyPress(Key.Enter, RawInputModifiers.None);
                    window.KeyRelease(Key.Enter, RawInputModifiers.None);
                }
                else
                {
                    var point = entry.TranslatePoint(new Point(entry.Bounds.Width / 2, entry.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                }
                Dispatcher.UIThread.RunJobs();
                var flyout = FlyoutBase.GetAttachedFlyout(entry).ShouldBeOfType<Flyout>();
                flyout.IsOpen.ShouldBeTrue();
                var content = flyout.Content.ShouldBeOfType<LockedPdkFlyout>();
                Capture((Visual)content.GetVisualRoot()!, $"choices-{language}", "The anchored flyout offers a chiplet, a new design and process help.");
                if (language == "en")
                {
                    var add = content.FindControl<Button>("AddChipletButton")!;
                    add.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                    Dispatcher.UIThread.RunJobs();
                    var editor = content.GetVisualDescendants().OfType<NewDieEditor>().Single();
                    editor.IsEffectivelyVisible.ShouldBeTrue();
                    editor.FindControl<ComboBox>("NewDieProcess")!.SelectedItem.ShouldBeSameAs(main.NewDie.SelectedProcess);
                    main.NewDie.SelectedProcess!.Selection.MemberPdkNames.ShouldContain(row.Name);
                    Capture((Visual)content.GetVisualRoot()!, "chiplet-process", "The chiplet editor preselects the locked PDK's process.");
                    editor.FindControl<Button>("CreateDieButton")!.RaiseEvent(
                        new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                    Dispatcher.UIThread.RunJobs();
                    row.IsLockedByProcess.ShouldBeFalse();
                    flyout.IsOpen.ShouldBeFalse();
                    Capture(pane, "unlocked", "The new chiplet is selected and its PDK is enabled.");
                    main.CommandManager.Undo();
                    row.IsLockedByProcess.ShouldBeTrue();
                    main.FileOperations.HasUnsavedChanges = false;
                    main.ShowProcessSelectionAsync = groups =>
                    {
                        var selection = new ProcessSelectionViewModel(groups, main.PreselectedProcessPdkName);
                        selection.SelectedChoice!.Selection.MemberPdkNames.ShouldContain(row.Name);
                        var picker = new ProcessSelectionView { DataContext = selection };
                        var pickerWindow = new Window { Width = 460, Height = 540, Content = picker };
                        pickerWindow.Show();
                        Capture(picker, "new-design-process", "File New opens with the requested fabrication process selected.");
                        pickerWindow.Close();
                        selection.ConfirmCommand.Execute(null);
                        return Task.FromResult(selection.Result);
                    };
                    var actions = (LockedPdkActionsViewModel)content.DataContext!;
                    await actions.NewDesignCommand.ExecuteAsync(null);
                    await main.FileOperations.LoadDesignFromPathAsync(Path.Combine(root.FullName, "examples", "Mach-Zehnder Interferometer.lun"));
                    main.LeftRail.ShowPdksCommand.Execute(null);
                }
                flyout.Hide();
            }
            ScreenshotArtifacts.WriteText(Path.Combine(output, "manifest.json"), JsonSerializer.Serialize(manifest));
        }
        finally
        {
            window.Close();
            LocalizationService.Instance.SetLanguage(previous);
        }

        void Capture(Visual visual, string name, string caption)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            ScreenshotArtifacts.SettleAnimations();
            var file = $"{manifest.Count + 1:00}-{name}.png";
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(visual.Bounds.Width),
                (int)Math.Ceiling(visual.Bounds.Height)));
            bitmap.Render(visual);
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(output, file)).Length.ShouldBeGreaterThan(1000);
            manifest.Add(new { file, caption });
        }
    }
}
