using System.Net;
using System.Net.Sockets;
using CAP.Avalonia.Services.AgentBridge.Contracts;
using CAP.Avalonia.ViewModels.Settings.AgentBridge;
using Moq;
using Shouldly;

namespace UnitTests.AgentBridge;

public sealed class AgentBridgeRecoveryTests
{
    [Fact]
    public async Task Recovery_WaitsForAcceptedWorkToDrain()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tool = new LifecycleProbeTool(async () => { entered.TrySetResult(); await release.Task; });
        await using var bridge = new BridgeRecoveryHarness(tool);
        await bridge.Host.ApplySettingsAsync();
        var request = bridge.AssertRequestAsync("""
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"lifecycle_probe","arguments":{}}}
            """);
        try
        {
            await entered.Task.WaitAsync(BridgeRecoveryHarness.Guard);
            (await bridge.NextListenerAsync()).Stop();
            var retry = await bridge.NextRetryAsync();
            retry.Release.TrySetResult();
            var applying = bridge.Host.ApplySettingsAsync();
            applying.IsCompleted.ShouldBeFalse("old accepted work still owns the endpoint");
            bridge.Host.IsRunning.ShouldBeFalse();
            release.TrySetResult();
            await applying.WaitAsync(BridgeRecoveryHarness.Guard);
            await bridge.WaitForRunningAsync();
            await bridge.AssertRequestAsync();
        }
        finally
        {
            release.TrySetResult();
            await BridgeLifecycleTestHarness.ObserveRequestAsync(request);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostListener_ReportsFailureAndRecoversRealRequests(bool dispose)
    {
        await using var bridge = new BridgeRecoveryHarness();
        await bridge.Host.ApplySettingsAsync();
        using var vm = new AgentBridgeSettingsViewModel(bridge.Preferences, bridge.Host, Mock.Of<IAgentConnection>());
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.Host.StatusChanged += (_, _) => { if (!bridge.Host.IsRunning) failed.TrySetResult(); };
        var listener = await bridge.Listener.Task.WaitAsync(BridgeRecoveryHarness.Guard);
        if (dispose) listener.Server.Dispose();
        else listener.Stop();

        await failed.Task.WaitAsync(BridgeRecoveryHarness.Guard);
        var retry = await bridge.NextRetryAsync();
        bridge.Host.IsRunning.ShouldBeFalse();
        bridge.Host.Port.ShouldBe(0);
        bridge.Host.LastError.ShouldNotBeNullOrWhiteSpace();
        bridge.Errors.ShouldHaveSingleItem();
        vm.IsListening.ShouldBeFalse();
        vm.StatusText.ShouldContain(bridge.Host.LastError!);

        var running = bridge.WaitForRunningAsync();
        retry.Release.SetResult();
        await running;
        bridge.Host.LastError.ShouldBeNull();
        vm.IsListening.ShouldBeTrue();
        await bridge.AssertRequestAsync();
    }

    [Fact]
    public async Task ArbitraryAcceptException_IsObservedAndRecovered()
    {
        await using var bridge = new BridgeRecoveryHarness();
        var failure = new InvalidOperationException("controlled accept failure");
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.Host.StatusChanged += (_, _) =>
        {
            if (bridge.Host.LastError == failure.Message) reported.TrySetResult();
        };
        bridge.BeforeAccept = () => throw failure;
        await bridge.Host.ApplySettingsAsync();
        var retry = await bridge.NextRetryAsync();
        await reported.Task.WaitAsync(BridgeRecoveryHarness.Guard);
        bridge.Host.IsRunning.ShouldBeFalse();
        bridge.Errors.ShouldContain(failure);
        bridge.BeforeAccept = null;
        retry.Release.SetResult();
        await bridge.WaitForRunningAsync();
        await bridge.AssertRequestAsync();
    }

    [Fact]
    public async Task BusyPort_RetriesWithCappedBackoff_ThenRecovers()
    {
        await using var bridge = new BridgeRecoveryHarness();
        using var blocker = new TcpListener(IPAddress.Loopback, bridge.Preferences.GetAgentBridgePort());
        blocker.Start();
        await bridge.Host.ApplySettingsAsync();
        BridgeRecoveryHarness.Retry? retry = null;
        foreach (var seconds in new[] { 1, 2, 4, 8, 16, 30, 30 })
        {
            retry?.Release.SetResult();
            retry = await bridge.NextRetryAsync();
            retry.Duration.ShouldBe(TimeSpan.FromSeconds(seconds));
            bridge.Host.IsRunning.ShouldBeFalse();
            bridge.Host.LastError.ShouldNotBeNullOrWhiteSpace();
        }
        blocker.Stop();
        retry!.Release.SetResult();
        await bridge.WaitForRunningAsync();
        await bridge.AssertRequestAsync();
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("stop")]
    [InlineData("retire")]
    public async Task IntentionalShutdown_CancelsPendingRecovery(string action)
    {
        await using var bridge = new BridgeRecoveryHarness();
        await bridge.Host.ApplySettingsAsync();
        (await bridge.Listener.Task.WaitAsync(BridgeRecoveryHarness.Guard)).Stop();
        var retry = await bridge.NextRetryAsync();
        if (action == "disable")
        {
            bridge.Preferences.SetAgentBridgeEnabled(false);
            await bridge.Host.ApplySettingsAsync();
        }
        else if (action == "stop") await bridge.Host.StopAsync();
        else await bridge.Host.RetireAsync();
        retry.Token.IsCancellationRequested.ShouldBeTrue();
        retry.Release.TrySetResult();
        bridge.Host.IsRunning.ShouldBeFalse();
        if (action == "retire")
        {
            await bridge.Host.ApplySettingsAsync();
            bridge.Host.IsRunning.ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SupersededSettings_DrainOldSession_AndUseLatestPort(bool initiallyBusy)
    {
        await using var bridge = new BridgeRecoveryHarness();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.BeforeAccept = () => release.Task;
        await bridge.Host.ApplySettingsAsync();
        await bridge.Listener.Task.WaitAsync(BridgeRecoveryHarness.Guard);
        try
        {
            bridge.Preferences.SetAgentBridgePort(BridgeRecoveryHarness.FreePort());
            var first = bridge.Host.ApplySettingsAsync();
            first.IsCompleted.ShouldBeFalse();
            bridge.Preferences.SetAgentBridgeEnabled(false);
            var second = bridge.Host.ApplySettingsAsync();
            bridge.Preferences.SetAgentBridgeEnabled(true);
            using var blocker = new TcpListener(IPAddress.Loopback, 0);
            blocker.Start();
            var finalPort = ((IPEndPoint)blocker.LocalEndpoint).Port;
            if (!initiallyBusy) blocker.Stop();
            bridge.Preferences.SetAgentBridgePort(finalPort);
            var latest = bridge.Host.ApplySettingsAsync();
            release.TrySetResult();
            await Task.WhenAll(first, second, latest).WaitAsync(BridgeRecoveryHarness.Guard);
            if (initiallyBusy)
            {
                bridge.Host.IsRunning.ShouldBeFalse();
                var retry = await bridge.NextRetryAsync();
                blocker.Stop();
                retry.Release.TrySetResult();
                await bridge.WaitForRunningAsync();
            }
            bridge.Host.IsRunning.ShouldBeTrue();
            bridge.Host.Port.ShouldBe(finalPort);
            bridge.Errors.Count.ShouldBe(initiallyBusy ? 1 : 0);
            await bridge.AssertRequestAsync();
        }
        finally { release.TrySetResult(); }
    }

    [Theory]
    [InlineData(29, 2)]
    [InlineData(30, 1)]
    public async Task Backoff_ResetsOnlyAfterContinuousStableListening(int uptimeSeconds, int expectedDelaySeconds)
    {
        await using var bridge = new BridgeRecoveryHarness();
        await bridge.Host.ApplySettingsAsync();
        (await bridge.NextListenerAsync()).Stop();
        var firstRetry = await bridge.NextRetryAsync();
        firstRetry.Duration.ShouldBe(TimeSpan.FromSeconds(1));
        firstRetry.Release.TrySetResult();
        await bridge.WaitForRunningAsync();
        var restarted = await bridge.NextListenerAsync();
        bridge.Clock.Advance(TimeSpan.FromSeconds(uptimeSeconds));
        restarted.Stop();
        var nextRetry = await bridge.NextRetryAsync();
        nextRetry.Duration.ShouldBe(TimeSpan.FromSeconds(expectedDelaySeconds));
        nextRetry.Release.TrySetResult();
        await bridge.WaitForRunningAsync();
        await bridge.AssertRequestAsync();
    }

    [Fact]
    public async Task OpeningSettingsAndApplyingUnchangedSettings_PreserveListener()
    {
        await using var bridge = new BridgeRecoveryHarness();
        await bridge.Host.ApplySettingsAsync();
        var listener = await bridge.Listener.Task.WaitAsync(BridgeRecoveryHarness.Guard);
        var socket = listener.Server;
        using (var vm = new AgentBridgeSettingsViewModel(bridge.Preferences, bridge.Host, Mock.Of<IAgentConnection>()))
        {
            vm.IsListening.ShouldBeTrue();
            vm.Token.ShouldNotBeNullOrWhiteSpace();
            await bridge.Host.ApplySettingsAsync();
            await vm.ApplyPortCommand.ExecuteAsync(null);
        }
        listener.Server.ShouldBeSameAs(socket);
        socket.IsBound.ShouldBeTrue();
        bridge.Errors.ShouldBeEmpty();
        await bridge.AssertRequestAsync();
    }
}
