using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.ResponsiveToolbar;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI;

/// <summary>Real toolbar layout, popup identity, focus and tour behavior across viewport sizes.</summary>
[Collection("LocalizationSingleton")]
public class ResponsiveToolbarTests
{
    /// <summary>Every requested viewport and theme variant fits its inline controls.</summary>
    [AvaloniaFact]
    public void WidthLanguageAndThemeMatrixHasNoClippingOrScrollbar()
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        var output = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        var manifest = new List<object>();
        var step = 0;
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        try
        {
            foreach (var locale in new[] { "en", "de" })
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            foreach (var width in new[] { 1920, 1440, 1280, 1024, 800 })
            {
                LocalizationService.Instance.SetLanguage(locale);
                var toolbar = new MainToolbarView { DataContext = vm, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top };
                var window = new Window { Width = width, Height = 200, Content = toolbar, RequestedThemeVariant = theme };
                try
                {
                    Show(window, toolbar);
                    Dispatcher.UIThread.RunJobs();
                    var panel = toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
                    window.ActualThemeVariant.ShouldBe(theme);
                    AssertFits(panel);
                    toolbar.GetVisualDescendants().OfType<ScrollViewer>().First()
                        .HorizontalScrollBarVisibility.ShouldBe(ScrollBarVisibility.Disabled);
                    if (width == 1920) panel.OverflowGroups.ShouldBeEmpty();
                    if (output == null) continue;
                    Directory.CreateDirectory(output);
                    var file = $"{++step:00}-{locale}-{theme}-{width}.png";
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    using var frame = window.CaptureRenderedFrame();
                    frame.ShouldNotBeNull();
                    frame.Save(Path.Combine(output, file));
                    manifest.Add(new { file, caption = $"{locale}, {theme}: toolbar at {width} pixels." });
                }
                finally { window.Close(); }
            }
            if (output != null)
            {
                CaptureOverflow(output, manifest);
                File.WriteAllText(Path.Combine(output, "manifest.json"),
                    System.Text.Json.JsonSerializer.Serialize(manifest));
            }
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    private static void CaptureOverflow(string output, List<object> manifest)
    {
        LocalizationService.Instance.SetLanguage("en");
        var toolbar = new MainToolbarView { DataContext = MainViewModelTestHelper.CreateMainViewModel(),
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Width = 800, Height = 720, Content = toolbar, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            Show(window, toolbar);
            Dispatcher.UIThread.RunJobs();
            var more = toolbar.FindControl<Button>("MoreToolsButton")!;
            more.Flyout!.ShowAt(more);
            Dispatcher.UIThread.RunJobs();
            more.Flyout.IsOpen.ShouldBeTrue();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using var frame = window.CaptureRenderedFrame();
            frame.ShouldNotBeNull();
            const string file = "21-overflow-open.png";
            frame.Save(Path.Combine(output, file));
            manifest.Add(new { file, caption = "The overflow exposes the original tools with readable labels." });
        }
        finally { window.Close(); }
    }

    /// <summary>Workspace priorities preserve commands and keyboard access.</summary>
    [AvaloniaFact]
    public void WorkspaceChangesAndKeyboardFocusKeepAllToolsReachable()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var toolbar = new MainToolbarView { DataContext = vm };
        var window = new Window { Width = 800, Height = 200, Content = toolbar };
        try
        {
            Show(window, toolbar);
            foreach (var workspace in Enum.GetValues<CAP.Avalonia.ViewModels.Workspaces.Workspace>())
            {
                vm.WorkspaceSwitch.Current = workspace;
                Dispatcher.UIThread.RunJobs();
                var panel = toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
                AssertFits(panel);
                var probe = toolbar.FindControl<Button>("ProbeToolButton")!;
                probe.Command.ShouldBeSameAs(vm.SetProbeModeCommand);
                probe.Focus();
                Dispatcher.UIThread.RunJobs();
                probe.GetVisualAncestors().OfType<ToolbarGroup>().First().Bounds.Left.ShouldBeGreaterThanOrEqualTo(0);
                AssertFits(panel);
            }
        }
        finally { window.Close(); }
    }

    /// <summary>Overflow preserves code-behind events and restores the original instances.</summary>
    [AvaloniaFact]
    public void OverflowUsesOriginalControlsAndRestoresThemAfterResize()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var toolbar = new MainToolbarView { DataContext = vm };
        var window = new Window { Width = 800, Height = 400, Content = toolbar };
        try
        {
            Show(window, toolbar);
            Dispatcher.UIThread.RunJobs();
            var panel = toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
            panel.OverflowGroups.ShouldNotBeEmpty();
            var groups = panel.Children.OfType<ToolbarGroup>().ToArray();
            var index = panel.OverflowGroups.First();
            var original = groups[index].Content;
            var more = toolbar.FindControl<Button>("MoreToolsButton")!;
            more.Flyout!.ShowAt(more);
            Dispatcher.UIThread.RunJobs();
            more.Flyout.IsOpen.ShouldBeTrue();
            ((StackPanel)((ScrollViewer)((Flyout)more.Flyout).Content!).Content!).Children
                .ShouldContain((Control)original!);
            var zoom = toolbar.FindControl<Button>("ZoomToFitButton")!;
            var clicked = false;
            toolbar.ZoomToFitRequested += (_, _) => clicked = true;
            zoom.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            clicked.ShouldBeTrue("the original code-behind event still reaches the shell");
            more.Flyout.IsOpen.ShouldBeFalse("an action closes the overflow");
            groups[index].Content.ShouldBeSameAs(original);
            window.Width = 1920;
            Dispatcher.UIThread.RunJobs();
            panel.OverflowGroups.ShouldBeEmpty();
            AssertFits(panel);
        }
        finally { window.Close(); }
    }

    /// <summary>The real tour overlay reveals a named toolbar target.</summary>
    [AvaloniaFact]
    public void TourCanRevealAnOverflowTargetWithoutLosingItsCommand()
    {
        var toolbar = new MainToolbarView { DataContext = MainViewModelTestHelper.CreateMainViewModel() };
        var tour = new CAP.Avalonia.Controls.TourAnchor.TourAnchorOverlay { Card = new TextBlock { Text = "Guide" } };
        var window = new Window { Width = 800, Height = 200, Content = new global::Avalonia.Controls.Grid { Children = { toolbar, tour } } };
        try
        {
            Show(window, toolbar);
            Dispatcher.UIThread.RunJobs();
            var panel = toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
            var target = toolbar.FindControl<Button>("ZoomToFitButton")!;
            var group = target.GetVisualAncestors().OfType<ToolbarGroup>().First();
            group.Bounds.X.ShouldBeLessThan(0);
            tour.TargetName = "ZoomToFitButton";
            Dispatcher.UIThread.RunJobs();
            group.Bounds.X.ShouldBeGreaterThanOrEqualTo(0);
            AssertFits(panel);
        }
        finally { window.Close(); }
    }

    /// <summary>Leaving the toolbar restores priorities without clearing an independent tour exemption.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusCanvasThenShrinkReleasesFocusPriorityButPreservesTour(bool revealForTour)
    {
        var viewButton = new Button { Content = "View" };
        var viewGroup = new ToolbarGroup { Width = 100, Priority = 10,
            Content = new StackPanel { Children = { viewButton, new Button { Content = "Grid" } } } };
        var primaryGroup = new ToolbarGroup { Width = 100, Priority = 100,
            Content = new StackPanel { Children = { new Button { Content = "Run" }, new Button { Content = "File" } } } };
        var panel = new PriorityToolbarPanel { Children = { viewGroup, primaryGroup, new Button { Width = 20 } } };
        var canvas = new global::Avalonia.Controls.Canvas { Focusable = true, Height = 100 };
        var window = new Window { Width = 300, Height = 300,
            Content = new StackPanel { Children = { panel, canvas } } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            viewButton.Focus().ShouldBeTrue();
            if (revealForTour) panel.Reveal(viewButton);
            Dispatcher.UIThread.RunJobs();
            window.Width = 160;
            Dispatcher.UIThread.RunJobs();
            panel.OverflowGroups.ShouldBe(new[] { 1 });
            window.Width = 300;
            Dispatcher.UIThread.RunJobs();
            canvas.Focus().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            window.Width = 160;
            Dispatcher.UIThread.RunJobs();
            panel.OverflowGroups.ShouldBe(new[] { revealForTour ? 1 : 0 });
            AssertFits(panel);
            panel.Reveal(null);
            Dispatcher.UIThread.RunJobs();
            panel.OverflowGroups.ShouldBe(new[] { 0 });
        }
        finally { window.Close(); }
    }

    private static void Show(Window window, MainToolbarView toolbar)
    {
        toolbar.Bind(CAP.Avalonia.Behaviors.WorkspaceAccentBehavior.WorkspaceProperty,
            new global::Avalonia.Data.Binding("WorkspaceSwitch.Current"));
        window.Show();
    }

    private static void AssertFits(PriorityToolbarPanel panel)
    {
        var groups = panel.Children.OfType<ToolbarGroup>().ToArray();
        for (var i = 0; i < groups.Length; i++)
        {
            if (panel.OverflowGroups.Contains(i)) continue;
            groups[i].Bounds.Left.ShouldBeGreaterThanOrEqualTo(0);
            groups[i].Bounds.Right.ShouldBeLessThanOrEqualTo(panel.Bounds.Width + 0.5);
            foreach (var button in groups[i].GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
            {
                var point = button.TranslatePoint(default, panel)!.Value;
                point.X.ShouldBeGreaterThanOrEqualTo(0);
                (point.X + button.Bounds.Width).ShouldBeLessThanOrEqualTo(panel.Bounds.Width + 0.5);
                button.Bounds.Height.ShouldBeGreaterThan(0);
            }
        }
        var more = panel.Children.OfType<Button>().Single();
        more.IsVisible.ShouldBe(panel.OverflowGroups.Count > 0);
        if (more.IsVisible) more.Bounds.Right.ShouldBeLessThanOrEqualTo(panel.Bounds.Width + 0.5);
    }
}
