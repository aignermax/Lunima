using Avalonia;
using CAP.Avalonia.ViewModels.Shell;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.Shell;

/// <summary>Phone/tablet layout state: when the side panes collapse and how they come back.</summary>
public class CompactLayoutViewModelTests
{
    private static readonly Size PhoneLandscape = new(844, 390);
    private static readonly Size TabletLandscape = new(1180, 820);
    private static readonly Size Desktop = new(1600, 900);

    [Fact]
    public void Browser_PhoneLandscape_CollapsesBothPanes_AndUsesTouchTargets()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: true);

        layout.UpdateViewport(PhoneLandscape);

        layout.IsCompact.ShouldBeTrue();
        layout.IsTouchMode.ShouldBeTrue();
        layout.ShowLibraryPanel.ShouldBeFalse();
        layout.ShowPropertiesPanel.ShouldBeFalse();
    }

    [Fact]
    public void Browser_TabletLandscape_KeepsThePanes()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: true);

        layout.UpdateViewport(TabletLandscape);

        layout.IsCompact.ShouldBeFalse();
        layout.ShowLibraryPanel.ShouldBeTrue();
        layout.ShowPropertiesPanel.ShouldBeTrue();
    }

    [Fact]
    public void Desktop_NarrowWindowWithMouse_KeepsTheDesktopLayout()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: false);

        layout.UpdateViewport(PhoneLandscape);

        layout.IsCompact.ShouldBeFalse("mouse users keep the panes at any window size");
        layout.IsTouchMode.ShouldBeFalse();
    }

    [Fact]
    public void FirstTouch_EnablesTouchTargets_AndTheCompactLayoutWhenNarrow()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: false);
        layout.UpdateViewport(Desktop);

        layout.NoteTouchInput();
        layout.IsTouchMode.ShouldBeTrue();
        layout.IsCompact.ShouldBeFalse();

        layout.UpdateViewport(PhoneLandscape);
        layout.IsCompact.ShouldBeTrue();
    }

    [Fact]
    public void Toggles_OpenOnePaneAtATime()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: true);
        layout.UpdateViewport(PhoneLandscape);

        layout.ToggleLibraryCommand.Execute(null);
        layout.ShowLibraryPanel.ShouldBeTrue();

        layout.TogglePropertiesCommand.Execute(null);
        layout.ShowPropertiesPanel.ShouldBeTrue();
        layout.ShowLibraryPanel.ShouldBeFalse();

        layout.TogglePropertiesCommand.Execute(null);
        layout.ShowPropertiesPanel.ShouldBeFalse();
    }

    [Fact]
    public void PickingATemplate_ClosesTheLibraryOnlyInTheCompactLayout()
    {
        var layout = new CompactLayoutViewModel(isBrowserHost: true);
        layout.UpdateViewport(PhoneLandscape);
        layout.ToggleLibraryCommand.Execute(null);

        layout.CloseLibraryAfterPick();
        layout.ShowLibraryPanel.ShouldBeFalse();

        layout.UpdateViewport(Desktop);
        layout.CloseLibraryAfterPick();
        layout.ShowLibraryPanel.ShouldBeTrue();
    }

    [Theory]
    [InlineData(844, 390, true)]
    [InlineData(1023, 800, true)]
    [InlineData(1280, 599, true)]
    [InlineData(1180, 820, false)]
    [InlineData(0, 0, false)]
    public void IsNarrow_Thresholds(double width, double height, bool narrow)
    {
        CompactLayoutViewModel.IsNarrow(new Size(width, height)).ShouldBe(narrow);
    }
}
