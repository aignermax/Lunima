using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvaloniaEdit;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.Views.Panels;
using Shouldly;
using UnitTests.Integration;
using UnitTests.UI.Showcase;

namespace UnitTests.UI.Flows;

/// <summary>Shared steps of the code-pane flow tests: load the MZI, find controls, use the pane menu, capture.</summary>
internal static class DesignTextPaneFlow
{
    private const int CaptureAttempts = 3;

    internal static async Task LoadMziAsync(MainViewModel vm)
    {
        var example = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun");
        (await vm.FileOperations.LoadDesignFromPathAsync(example)).ShouldBeTrue();
        vm.DesignText.TypingDelay = TimeSpan.Zero;
        vm.DesignText.DesignChangeDelay = TimeSpan.Zero;
        UiInput.RunJobs();
    }

    internal static TextEditor SingleEditor(Visual root) =>
        UiInput.Descendants<TextEditor>(root).Single(e => e.Name == "DesignTextEditor");

    internal static T Named<T>(Visual root, string name) where T : Control =>
        UiInput.Descendants<T>(root).Single(c => c.Name == name);

    /// <summary>Right-clicks the control through the window's input pipeline; returns its open context menu.</summary>
    internal static ContextMenu RightClick(Window window, Control control)
    {
        var point = UiInput.PointIn(window, control);
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.RightMouseButton);
        window.MouseUp(point, MouseButton.Right);
        UiInput.RunJobs();
        var menu = control.ContextMenu.ShouldNotBeNull();
        menu.IsOpen.ShouldBeTrue($"right-click on {control.Name} opens the pane menu");
        menu.ShouldBeOfType<DesignTextPaneMenu>();
        return menu;
    }

    internal static MenuItem MenuItem(ContextMenu menu, string name) =>
        menu.Items.OfType<MenuItem>().Single(item => item.Name == name);

    /// <summary>Clicks a menu entry (the popup is its own top level, so the click is raised on the item).</summary>
    internal static void Invoke(ContextMenu menu, string name)
    {
        var item = MenuItem(menu, name);
        item.IsVisible.ShouldBeTrue($"{name} is offered");
        item.RaiseEvent(new RoutedEventArgs(global::Avalonia.Controls.MenuItem.ClickEvent));
        menu.Close();
        UiInput.RunJobs();
    }

    internal static async Task WaitUntil(Func<bool> condition, string because)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), because);
            await Task.Delay(20);
            UiInput.RunJobs();
        }
    }

    internal static void Capture(TopLevel window, string name)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return;
        var directory = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1861");
        Directory.CreateDirectory(directory);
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

    /// <summary>Focuses the editor and selects <paramref name="value"/> right after <paramref name="prefix"/>.</summary>
    internal static void SelectValue(TextEditor editor, string prefix, string value)
    {
        editor.TextArea.Focus();
        var start = editor.Text.IndexOf(prefix + value, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{prefix}{value}' is in the text");
        editor.Select(start + prefix.Length, value.Length);
        UiInput.RunJobs();
    }
}
