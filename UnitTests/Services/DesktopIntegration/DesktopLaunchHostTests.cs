using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Services.DesktopIntegration.Hosting;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.Services.DesktopIntegration;

/// <summary>
/// A link clicked while the desktop app runs: the second start hands it over and exits, and the
/// running editor opens the design.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesktopLaunchHostTests
{
    private const int OpenTimeoutMs = 10000;
    private const int PollMs = 20;

    [AvaloniaFact]
    public async Task LinkForwardedByASecondStart_OpensInTheRunningEditor()
    {
        var pipe = $"lunima-test-{Guid.NewGuid():N}"[..28];
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        await vm.Launches.OpenStartupAsync();
        await using var host = DesktopLaunchHost.Attach(vm, () => null, pipe);
        (await host.WhenListeningAsync()).ShouldBeTrue();
        var json = File.ReadAllText(Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun"));
        var link = DesktopLaunchLink.Create(DesignShareLink.Create(DesignShareLink.PublicAppUrl, json));
        vm.Launches.ReadClipboard = () => Task.FromResult(link.ClipboardText);

        var forwarded = await Task.Run(() => DesktopLaunchHost.ForwardToRunningInstance([link.Url], pipe));

        forwarded.ShouldBeTrue();
        await PumpUntilAsync(() => vm.Canvas.Components.Count > 0);
        vm.FileOperations.CurrentFilePath.ShouldBeNull();
    }

    [AvaloniaFact]
    public async Task StopOnExit_DoesNotStallTheUiThread()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var host = DesktopLaunchHost.Attach(vm, () => null, $"lunima-test-{Guid.NewGuid():N}"[..28]);
        await host.WhenListeningAsync();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        host.Stop(TimeSpan.FromSeconds(5));

        watch.ElapsedMilliseconds.ShouldBeLessThan(1000, "the exit handler must not wait on the UI thread it blocks");
    }

    [Fact]
    public void PlainStart_IsNeverForwarded()
    {
        DesktopLaunchHost.ForwardToRunningInstance(["--verbose"], $"lunima-test-{Guid.NewGuid():N}"[..28]).ShouldBeFalse();
    }

    private static async Task PumpUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(OpenTimeoutMs);
        while (!condition())
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "the forwarded design did not open");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(PollMs);
        }
    }
}
