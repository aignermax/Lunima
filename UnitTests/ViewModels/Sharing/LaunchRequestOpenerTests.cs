using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.ViewModels;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.ViewModels.Sharing;

/// <summary>
/// A design handed over from the web app opens in the real editor as an unsaved copy, only when
/// the clipboard still holds what the click put there, and never before the startup open.
/// </summary>
[Collection("LocalizationSingleton")]
public class LaunchRequestOpenerTests
{
    private static string ExampleJson(string name) =>
        File.ReadAllText(Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), name));

    [Fact]
    public async Task ClipboardHandoff_OpensTheHandedOverDesign_AsAnUnsavedCopy()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var launch = DesktopLaunchLink.Create(DesignShareLink.Create(DesignShareLink.PublicAppUrl, ExampleJson("Mach-Zehnder Interferometer.lun")));
        vm.Launches.ReadClipboard = () => Task.FromResult<string?>(launch.ClipboardText ?? launch.Url);
        var request = LaunchRequestParser.Parse([launch.Url], Path.GetTempPath()).ShouldNotBeNull();

        (await vm.Launches.OpenAsync(request)).ShouldBeTrue();

        vm.Canvas.Components.Count.ShouldBeGreaterThan(0);
        vm.FileOperations.CurrentFilePath.ShouldBeNull("a handed-over design is a copy until it is saved");
    }

    [Fact]
    public async Task ClipboardHandoff_WithDesignTooLargeForAShareLink_StillOpens()
    {
        var json = File.ReadAllText(await RoutingFixtures.PathAsync(RoutingFixture.NestedArrays));
        DesignShareLink.TryCreate(DesignShareLink.PublicAppUrl, json).ShouldBeNull("the case only matters for designs links refuse");
        var shareLink = DesignShareLink.Create(DesignShareLink.PublicAppUrl, json);
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.Launches.ReadClipboard = () => Task.FromResult<string?>(shareLink);

        (await vm.Launches.OpenAsync(new LaunchRequest.ClipboardHandoff(DesktopLaunchLink.HashOf(shareLink)))).ShouldBeTrue();

        vm.Canvas.Components.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ClipboardHandoff_WhenTheClipboardChanged_OpensNothing_AndSaysWhy()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.Launches.ReadClipboard = () => Task.FromResult<string?>("something the user copied later");

        (await vm.Launches.OpenAsync(new LaunchRequest.ClipboardHandoff("0123456789abcdef"))).ShouldBeFalse();

        vm.Canvas.Components.Count.ShouldBe(0);
        vm.StatusText.ShouldContain("clipboard", Case.Insensitive);
    }

    [Fact]
    public async Task ClipboardHandoff_WithoutClipboard_OpensNothing()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();

        (await vm.Launches.OpenAsync(new LaunchRequest.ClipboardHandoff("0123456789abcdef"))).ShouldBeFalse();
    }

    [Fact]
    public async Task ClipboardHandoff_ReadsAgain_WhenTheClipboardIsNotReadableYet()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var shareLink = DesignShareLink.Create(DesignShareLink.PublicAppUrl, ExampleJson("Mach-Zehnder Interferometer.lun"));
        var reads = 0;
        vm.Launches.ReadClipboard = () => Task.FromResult(++reads == 1 ? null : shareLink);

        (await vm.Launches.OpenAsync(new LaunchRequest.ClipboardHandoff(DesktopLaunchLink.HashOf(shareLink)))).ShouldBeTrue();

        reads.ShouldBe(2);
        vm.Canvas.Components.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task SubmittedRequestThatFails_IsReported_NotThrown()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        await vm.Launches.OpenStartupAsync();
        vm.Launches.ReadClipboard = () => throw new InvalidOperationException("clipboard exploded");

        vm.Launches.Submit(new LaunchRequest.ClipboardHandoff("0123456789abcdef"));

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!(vm.StatusText?.Contains("clipboard exploded", StringComparison.Ordinal) ?? false))
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "the failure was not reported");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task DamagedLink_IsReported()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();

        (await vm.Launches.OpenAsync(new LaunchRequest.DamagedLink())).ShouldBeFalse();

        vm.StatusText.ShouldContain("damaged", Case.Insensitive);
    }

    [Fact]
    public async Task RequestArrivingBeforeTheStartupOpen_WaitsForIt_ThenOpens()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();

        vm.Launches.Submit(new LaunchRequest.SharedDesign(ExampleJson("Mach-Zehnder Interferometer.lun")));
        vm.Canvas.Components.Count.ShouldBe(0, "the editor is not ready before its startup open");

        await vm.Launches.OpenStartupAsync();

        vm.Canvas.Components.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task StartupRequest_OpensInsteadOfTheLastProject()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.Launches.SetStartupRequest(new LaunchRequest.SharedDesign(ExampleJson("Mach-Zehnder Interferometer.lun")));

        await vm.Launches.OpenStartupAsync();

        vm.Canvas.Components.Count.ShouldBeGreaterThan(0);
        vm.FileOperations.CurrentFilePath.ShouldBeNull();
    }
}
