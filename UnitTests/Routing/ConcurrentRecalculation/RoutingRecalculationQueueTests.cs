using CAP_Core.Components.Connections;
using Shouldly;
using Xunit;

namespace UnitTests.Routing.ConcurrentRecalculation;

/// <summary>Deferred requests retain cancellation and error reporting without losing later work.</summary>
public class RoutingRecalculationQueueTests
{
    /// <summary>A failed deferred request does not discard the next request or retain the gate.</summary>
    [Fact]
    public async Task DeferredFailure_DrainsRemainingWorkAndReleasesGate()
    {
        var queue = new RoutingRecalculationQueue();
        bool completed = false;
        var error = Should.Throw<InvalidOperationException>(() => queue.Run(() =>
        {
            queue.Run(() => throw new InvalidOperationException("deferred failure"), default);
            queue.Run(() => completed = true, default);
            completed.ShouldBeFalse();
        }, default));

        error.Message.ShouldBe("deferred failure");
        completed.ShouldBeTrue();
        (await queue.RunAsync(() => { }, default)).ShouldBeTrue();
    }

    /// <summary>Canceling a deferred request leaves independently queued work intact.</summary>
    [Fact]
    public void DeferredCancellation_SkipsOnlyCanceledRequest()
    {
        var queue = new RoutingRecalculationQueue();
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        queue.Run(() =>
        {
            queue.Run(() => calls += 10, cancellation.Token);
            queue.Run(() => calls++, default);
            cancellation.Cancel();
        }, default);

        calls.ShouldBe(1);
    }

    /// <summary>An observer failure after pending admission must not leak the acquired permit.</summary>
    [Fact]
    public async Task ThrowingAdmissionObserver_ReleasesPendingAdmission()
    {
        var queue = new RoutingRecalculationQueue();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = queue.RunAsync(() =>
        {
            entered.SetResult();
            if (!release.Wait(PausedRecalculation.Timeout)) throw new TimeoutException();
        }, default);
        await entered.Task.WaitAsync(PausedRecalculation.Timeout);
        queue.OnAdmissionRequested = _ => throw new InvalidOperationException("observer failure");
        var second = queue.RunAsync(() => throw new Exception("must not execute"), default);
        release.Set();
        (await first.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        var error = await Should.ThrowAsync<InvalidOperationException>(
            () => second.WaitAsync(PausedRecalculation.Timeout));
        error.Message.ShouldBe("observer failure");
        queue.OnAdmissionRequested = null;
        (await queue.RunAsync(() => { }, default).WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
    }
}
