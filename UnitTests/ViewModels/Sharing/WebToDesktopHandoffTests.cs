using CAP.Avalonia.Services.DesktopHandoff;
using CAP_Core.Update;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.ViewModels.Sharing;

/// <summary>
/// End to end without a browser: a design open in the web app's editor is handed over by
/// "Open in Lunima Desktop" and arrives complete in a second editor acting as the desktop app.
/// </summary>
[Collection("LocalizationSingleton")]
public class WebToDesktopHandoffTests
{
    [Theory]
    [InlineData("EBeam Mach-Zehnder Interferometer.lun")]
    [InlineData("Two Chiplets - Edge-Coupler Link.lun")]
    public async Task DesignOpenInTheWebApp_ArrivesInTheDesktopApp(string example)
    {
        var web = MainViewModelTestHelper.CreateMainViewModel();
        var path = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), example);
        (await web.Launches.OpenAsync(new LaunchRequest.DesignFile(path))).ShouldBeTrue();
        var launcher = new OpenInDesktopViewModelTests.FakeLauncher(ClientPlatform.Linux);
        web.OpenInDesktop.Connect(launcher, Mock.Of<IReleaseCatalog>());

        web.OpenInDesktop.OpenCommand.Execute(null);
        var launch = launcher.Launches.ShouldHaveSingleItem();

        var desktop = MainViewModelTestHelper.CreateMainViewModel();
        desktop.Launches.ReadClipboard = () => Task.FromResult(launch.ClipboardText);
        var request = LaunchRequestParser.Parse([launch.Url], Path.GetTempPath()).ShouldNotBeNull();
        (await desktop.Launches.OpenAsync(request)).ShouldBeTrue();

        desktop.Canvas.Components.Count.ShouldBe(web.Canvas.Components.Count);
        desktop.Canvas.Connections.Count.ShouldBe(web.Canvas.Connections.Count);
        desktop.FileOperations.CurrentFilePath.ShouldBeNull("the desktop opens a copy");
    }
}
