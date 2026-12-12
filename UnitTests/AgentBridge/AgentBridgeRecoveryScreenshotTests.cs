using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services.AgentBridge.Contracts;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Settings.AgentBridge;
using CAP.Avalonia.Views;
using Moq;
using Shouldly;
using UnitTests.UI;

namespace UnitTests.AgentBridge;

/// <summary>Captures the existing settings status through a real listener outage and recovery.</summary>
[Collection("LocalizationSingleton")]
public sealed class AgentBridgeRecoveryScreenshotTests
{
    [AvaloniaFact]
    [Trait("Category", "UiScreenshots")]
    public async Task Settings_ReflectListenerFailureAndRecovery()
    {
        await using var bridge = new BridgeRecoveryHarness();
        await bridge.Host.ApplySettingsAsync();
        using var vm = new AgentBridgeSettingsViewModel(bridge.Preferences, bridge.Host, Mock.Of<IAgentConnection>());
        var page = new AgentBridgeSettingsPage(vm, LocalizationService.Instance);
        var window = new SettingsWindow { DataContext = new SettingsWindowViewModel(new ISettingsPage[] { page }) };
        var output = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (!string.IsNullOrEmpty(output)) Directory.CreateDirectory(Path.Combine(output, "issue-1745"));
        window.Show();
        try
        {
            vm.IsListening.ShouldBeTrue();
            Capture(window, output, "01-listening.png");
            var failure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bridge.Host.StatusChanged += (_, _) => { if (!bridge.Host.IsRunning) failure.TrySetResult(); };
            (await bridge.Listener.Task.WaitAsync(BridgeRecoveryHarness.Guard)).Stop();
            await failure.Task.WaitAsync(BridgeRecoveryHarness.Guard);
            var retry = await bridge.NextRetryAsync();
            vm.IsListening.ShouldBeFalse();
            vm.StatusText.ShouldContain(bridge.Host.LastError!);
            Capture(window, output, "02-listener-failed.png");
            var running = bridge.WaitForRunningAsync();
            retry.Release.TrySetResult();
            await running;
            vm.IsListening.ShouldBeTrue();
            await bridge.AssertRequestAsync();
            Capture(window, output, "03-recovered.png");
            if (!string.IsNullOrEmpty(output))
                ScreenshotArtifacts.WriteText(Path.Combine(output, "issue-1745", "manifest.json"), """
                    [
                      {"file":"01-listening.png","caption":"Settings shows the bridge listening on its configured port."},
                      {"file":"02-listener-failed.png","caption":"The listener outage appears with its error while automatic recovery waits."},
                      {"file":"03-recovered.png","caption":"The bridge automatically resumes listening and answers MCP requests."}
                    ]
                    """);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Capture(Window window, string? output, string file)
    {
        Dispatcher.UIThread.RunJobs();
        if (string.IsNullOrEmpty(output)) return;
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(output, "issue-1745", file)).Length.ShouldBeGreaterThan(0);
    }
}
