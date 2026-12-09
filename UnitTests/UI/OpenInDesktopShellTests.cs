using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Sharing;
using CAP_Core.Update;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.ViewModels.Sharing;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The real editor shell shows "Open in app" only where a design can be handed over (the web app)
/// and the banner only for a design opened from a share link — never in the desktop app.
/// </summary>
[Collection("LocalizationSingleton")]
public class OpenInDesktopShellTests
{
    [AvaloniaFact]
    public void EntryPoints_AppearOnlyInTheWebApp_AndTheBannerOnlyForSharedDesigns()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var window = new MainWindow { Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.DataContext = vm;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var banner = window.GetVisualDescendants().OfType<OpenInDesktopBanner>().ShouldHaveSingleItem();
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "OpenInDesktopButton");
            banner.IsVisible.ShouldBeFalse("the desktop app has nothing to hand over");
            button.IsVisible.ShouldBeFalse();

            vm.OpenInDesktop.Connect(new OpenInDesktopViewModelTests.FakeLauncher(ClientPlatform.Windows), Mock.Of<IReleaseCatalog>());
            Dispatcher.UIThread.RunJobs();
            button.IsVisible.ShouldBeTrue();
            banner.IsVisible.ShouldBeFalse("a plain visit is not a shared design");

            vm.OpenInDesktop.OfferForSharedDesign();
            Dispatcher.UIThread.RunJobs();
            banner.IsVisible.ShouldBeTrue();
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
