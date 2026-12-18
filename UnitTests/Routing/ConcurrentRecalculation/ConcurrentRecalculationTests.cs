using CAP_Core.Components.Connections;
using Shouldly;
using UnitTests.Routing.Snapshots;
using Xunit;

namespace UnitTests.Routing.ConcurrentRecalculation;

/// <summary>Controlled overlap at the production repair boundary, including cancellation and completion.</summary>
public class ConcurrentRecalculationTests
{
    /// <summary>The failed-attempt cache and router budget remain owned while a repair route is suspended.</summary>
    [Fact]
    public async Task RecalculationDuringRepairAttempt_CannotEnterSharedRepairState()
    {
        var (manager, _, _) = ContentionRepairTests.BuildCorridorDetourScene(out var router);
        await using var overlap = new PausedRecalculation(manager, pauseInsideRepair: router);
        await overlap.WaitUntilPaused();
        manager.LastContentionRepairAttemptCount.ShouldBe(1);
        manager.CaptureContentionFailures().Length.ShouldBe(1, "the repair has inserted its in-flight attempt key");
        var next = overlap.Track(manager.RecalculateAllTransmissionsAsync());

        await overlap.AssertContenderQueued();
        overlap.Release();
        (await overlap.First.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        (await next.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        overlap.RepairPasses.ShouldBe(2);
        manager.Connections.ShouldAllBe(c => c.IsPathValid && !c.IsBlockedFallback);
        manager.LastContentionRepairNodesExpanded.ShouldBeLessThanOrEqualTo(manager.ContentionRepairWorkBudget);
    }

    /// <summary>Async callers wait; synchronous requests return immediately and run after the active pass.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OverlappingRecalculations_QueueUntilRepairCompletes(bool firstSynchronous, bool synchronous)
    {
        var fixture = new RoutingSnapshotFixture();
        var originals = fixture.Manager.Connections.ToArray();
        await using var overlap = new PausedRecalculation(fixture.Manager, synchronous: firstSynchronous);
        await overlap.WaitUntilPaused();
        var second = overlap.Track(synchronous
            ? Task.Run(() => { fixture.Manager.RecalculateAllTransmissions(); return true; })
            : fixture.Manager.RecalculateAllTransmissionsAsync());

        if (synchronous)
            (await second.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        else
        {
            await overlap.AssertContenderQueued();
            second.IsCompleted.ShouldBeFalse();
        }
        overlap.RepairPasses.ShouldBe(1);
        overlap.Release();
        (await overlap.First.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        (await second.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        overlap.RepairPasses.ShouldBe(2, "queued work must actually run through repair");
        fixture.Manager.Connections.ShouldBe(originals, ignoreOrder: true);
        fixture.Manager.Connections.ShouldAllBe(c => c.IsPathValid && c.RoutedPath != null);
    }

    /// <summary>A phase callback can request another synchronous pass without nesting or deadlocking.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReentrantSynchronousRecalculation_IsDeferredUntilCallbackReturns(bool useProgressCallback)
    {
        var fixture = new RoutingSnapshotFixture();
        int passes = 0;
        bool callbackReturned = false;
        void RequestRecalculation()
        {
            if (callbackReturned) return;
            fixture.Manager.RecalculateAllTransmissions();
            passes.ShouldBe(1);
            callbackReturned = true;
        }
        fixture.Manager.OnRoutingPhaseChanged = phase =>
        {
            if (phase != RoutingPhase.Initial) return;
            if (++passes == 1 && !useProgressCallback) RequestRecalculation();
            if (passes > 1) callbackReturned.ShouldBeTrue();
        };

        (await fixture.Manager.RecalculateAllTransmissionsAsync(
            useProgressCallback ? RequestRecalculation : null)
            .WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        passes.ShouldBe(2);
    }

    /// <summary>A canceled waiter completes without waiting for, or canceling, the active pass.</summary>
    [Fact]
    public async Task CancelQueuedRecalculation_ReturnsFalse_AndNextRequestRuns()
    {
        var fixture = new RoutingSnapshotFixture();
        await using var overlap = new PausedRecalculation(fixture.Manager);
        await overlap.WaitUntilPaused();
        using var cancellation = new CancellationTokenSource();
        int callbacks = 0;
        var canceled = overlap.Track(fixture.Manager.RecalculateAllTransmissionsAsync(
            () => callbacks++, cancellation.Token));
        await overlap.AssertContenderQueued();
        cancellation.Cancel();

        (await canceled.WaitAsync(PausedRecalculation.Timeout)).ShouldBeFalse();
        callbacks.ShouldBe(0);
        overlap.First.IsCompleted.ShouldBeFalse();
        var next = overlap.Track(fixture.Manager.RecalculateAllTransmissionsAsync());
        overlap.Release();
        (await next.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        (await overlap.First).ShouldBeTrue();
    }

    /// <summary>Cancellation of the active repair preserves the independently queued request.</summary>
    [Fact]
    public async Task CancelActiveRecalculation_QueuedReplacementCompletes()
    {
        var fixture = new RoutingSnapshotFixture();
        using var cancellation = new CancellationTokenSource();
        await using var overlap = new PausedRecalculation(fixture.Manager, cancellation.Token);
        await overlap.WaitUntilPaused();
        var next = overlap.Track(fixture.Manager.RecalculateAllTransmissionsAsync());
        await overlap.AssertContenderQueued();
        cancellation.Cancel();
        overlap.Release();

        (await overlap.First.WaitAsync(PausedRecalculation.Timeout)).ShouldBeFalse();
        (await next.WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
    }

    /// <summary>A failed pass propagates its exception and releases ownership.</summary>
    [Fact]
    public async Task FailedRecalculation_ReleasesNextRequest()
    {
        var fixture = new RoutingSnapshotFixture();
        fixture.Manager.OnRoutingPhaseChanged = _ => throw new InvalidOperationException("callback failure");
        var error = await Should.ThrowAsync<InvalidOperationException>(
            () => fixture.Manager.RecalculateAllTransmissionsAsync().WaitAsync(PausedRecalculation.Timeout));
        error.Message.ShouldBe("callback failure");
        fixture.Manager.OnRoutingPhaseChanged = null;

        (await fixture.Manager.RecalculateAllTransmissionsAsync().WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
    }

    /// <summary>Routing one document does not prevent an independent document from completing.</summary>
    [Fact]
    public async Task IndependentManagers_DoNotWaitForEachOther()
    {
        await using var overlap = new PausedRecalculation(new RoutingSnapshotFixture().Manager);
        await overlap.WaitUntilPaused();
        var independent = new RoutingSnapshotFixture();

        (await independent.Manager.RecalculateAllTransmissionsAsync().WaitAsync(PausedRecalculation.Timeout)).ShouldBeTrue();
        overlap.First.IsCompleted.ShouldBeFalse();
    }
}
