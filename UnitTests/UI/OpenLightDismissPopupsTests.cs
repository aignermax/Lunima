using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Behaviors;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Window-wide gestures (Home's Esc and dim click) yield to an open menu or flyout; tooltips,
/// which are not light-dismiss, never block them.
/// </summary>
public class OpenLightDismissPopupsTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnyOpenOver_SeesOnlyOpenLightDismissPopupsOfTheSameWindow(bool lightDismiss)
    {
        OpenLightDismissPopups.EnsureTracking();
        var anchor = new Button { Content = "anchor" };
        var popup = new Popup { PlacementTarget = anchor, IsLightDismissEnabled = lightDismiss, Child = new TextBlock { Text = "menu" } };
        var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { anchor, popup } } };
        var other = new Window { Width = 300, Height = 200, Content = new Button() };
        window.Show();
        other.Show();
        try
        {
            OpenLightDismissPopups.AnyOpenOver(anchor).ShouldBeFalse();

            popup.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            OpenLightDismissPopups.AnyOpenOver(anchor).ShouldBe(lightDismiss);
            OpenLightDismissPopups.AnyOpenOver((Button)other.Content!).ShouldBeFalse("a popup over another window does not count");

            popup.IsOpen = false;
            Dispatcher.UIThread.RunJobs();
            OpenLightDismissPopups.AnyOpenOver(anchor).ShouldBeFalse();
        }
        finally
        {
            window.Close();
            other.Close();
        }
    }
}
