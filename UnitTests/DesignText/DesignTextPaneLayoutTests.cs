using CAP.Avalonia.ViewModels.DesignText;
using CAP_Core.Preferences;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.DesignText;

/// <summary>
/// Where the code pane lives: beside the canvas, full screen or in its own window, and how a
/// drag that leaves it too narrow closes it with the default width remembered for next time.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignTextPaneLayoutTests
{
    [Fact]
    public void FullScreen_TogglesOnlyWhileDocked_AndEscLeavesIt()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var pane = main.DesignText;

        pane.ToggleFullScreenCommand.Execute(null);
        pane.IsOpen.ShouldBeTrue("full screen from the menu opens the pane");
        pane.IsFullScreen.ShouldBeTrue();
        pane.CanEnterFullScreen.ShouldBeFalse();

        pane.ExitFullScreen().ShouldBeTrue();
        pane.IsFullScreen.ShouldBeFalse();
        pane.ExitFullScreen().ShouldBeFalse("Esc outside full screen is left to the canvas");
    }

    [Fact]
    public void OpenInWindow_NeedsAWindowingHost_AndLeavesFullScreen()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var pane = main.DesignText;
        pane.ToggleWindowCommand.Execute(null);
        pane.IsDetached.ShouldBeFalse("the web app has no windows");
        pane.CanOpenWindow.ShouldBeFalse();

        pane.CanDetach = true;
        pane.ToggleFullScreenCommand.Execute(null);
        pane.ToggleWindowCommand.Execute(null);

        pane.IsDetached.ShouldBeTrue();
        pane.IsFullScreen.ShouldBeFalse();
        pane.IsDocked.ShouldBeFalse();
        pane.CanEnterFullScreen.ShouldBeFalse("full screen is a docked layout");
        pane.ToggleFullScreenCommand.Execute(null);
        pane.IsFullScreen.ShouldBeFalse();

        pane.DockBack();
        pane.IsDocked.ShouldBeTrue("closing the window docks the pane back, still open");
    }

    [Fact]
    public void ClosingThePane_EndsFullScreenAndTheWindow()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var pane = main.DesignText;
        pane.CanDetach = true;
        pane.ToggleWindowCommand.Execute(null);

        pane.CloseCommand.Execute(null);

        pane.IsDetached.ShouldBeFalse();
        pane.IsFullScreen.ShouldBeFalse();
        pane.OpenCommand.Execute(null);
        pane.IsDocked.ShouldBeTrue("reopening shows the pane beside the canvas");
    }

    [Fact]
    public void CollapseFromDrag_ClosesThePane_AndRemembersTheDefaultWidth()
    {
        var preferences = new MemoryPreferences { Width = 700, Open = true };
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var pane = new DesignTextPaneViewModel(DesignTextTestDesigns.ApplierOf(main),
            new DesignTextGenerators(() => "", () => ""), preferences);
        pane.PaneWidth.ShouldBe(700);

        pane.CollapseFromDrag();

        pane.IsOpen.ShouldBeFalse();
        pane.PaneWidth.ShouldBe(DesignTextPaneViewModel.DefaultPaneWidth);
        preferences.Width.ShouldBe(DesignTextPaneViewModel.DefaultPaneWidth, "the next start opens at the default width");
        preferences.Open.ShouldBeFalse();
        pane.Dispose();
    }

    private sealed class MemoryPreferences : IDesignTextPanePreferences
    {
        public double Width { get; set; }
        public bool Open { get; set; }
        public bool GetDesignTextPaneOpen() => Open;
        public void SetDesignTextPaneOpen(bool isOpen) => Open = isOpen;
        public double GetDesignTextPaneWidth() => Width;
        public void SetDesignTextPaneWidth(double width) => Width = width;
    }
}
