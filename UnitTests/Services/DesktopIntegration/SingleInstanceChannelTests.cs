using System.Buffers.Binary;
using System.IO.Pipes;
using CAP.Avalonia.Services.DesktopIntegration;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopIntegration;

/// <summary>
/// The per-user pipe that hands a second start's link or file to the instance already running:
/// over a real pipe, with exactly one listener, and robust against clients that misbehave.
/// </summary>
public class SingleInstanceChannelTests
{
    private const int DeliveryTimeoutMs = 5000;

    private static string UniquePipe() => $"lunima-test-{Guid.NewGuid():N}"[..28];

    [Fact]
    public async Task ForwardedRequest_ReachesTheRunningInstance()
    {
        var pipe = UniquePipe();
        var received = new TaskCompletionSource<LaunchMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var listener = SingleInstanceChannel.Listen(pipe, message => { received.TrySetResult(message); return Task.CompletedTask; });
        (await listener.WhenStartedAsync()).ShouldBeTrue();

        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["lunima://open#design=x", "b.lun"], "/work")).ShouldBeTrue();

        var message = await received.Task.WaitAsync(TimeSpan.FromMilliseconds(DeliveryTimeoutMs));
        message.Args.ShouldBe(["lunima://open#design=x", "b.lun"]);
        message.WorkingDirectory.ShouldBe("/work");
    }

    [Fact]
    public async Task SeveralForwards_AreAllDelivered_InOrder()
    {
        var pipe = UniquePipe();
        var received = new List<string>();
        await using var listener = SingleInstanceChannel.Listen(pipe, message => { lock (received) received.Add(message.Args[0]); return Task.CompletedTask; });
        await listener.WhenStartedAsync();

        for (var i = 0; i < 3; i++)
            SingleInstanceChannel.TryForward(pipe, new LaunchMessage([$"{i}.lun"], "/")).ShouldBeTrue();

        lock (received)
            received.ShouldBe(["0.lun", "1.lun", "2.lun"]);
    }

    [Fact]
    public void WithoutRunningInstance_ForwardFails_SoTheStartOpensItItself()
    {
        SingleInstanceChannel.TryForward(UniquePipe(), new LaunchMessage(["a.lun"], "/")).ShouldBeFalse();
    }

    [Fact]
    public async Task SecondInstance_DoesNotTakeTheChannelOver()
    {
        var pipe = UniquePipe();
        var first = new List<LaunchMessage>();
        var second = new List<LaunchMessage>();
        await using var firstListener = SingleInstanceChannel.Listen(pipe, m => { first.Add(m); return Task.CompletedTask; });
        (await firstListener.WhenStartedAsync()).ShouldBeTrue();
        await using var secondListener = SingleInstanceChannel.Listen(pipe, m => { second.Add(m); return Task.CompletedTask; });
        (await secondListener.WhenStartedAsync()).ShouldBeFalse();

        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["a.lun"], "/")).ShouldBeTrue();

        first.Count.ShouldBe(1);
        second.ShouldBeEmpty();
        firstListener.IsListening.ShouldBeTrue();
    }

    [Fact]
    public async Task ClientsThatMisbehave_DoNotStopTheListener()
    {
        var pipe = UniquePipe();
        var received = new List<LaunchMessage>();
        await using var listener = SingleInstanceChannel.Listen(pipe, m => { received.Add(m); return Task.CompletedTask; });
        await listener.WhenStartedAsync();

        await SendRawAsync(pipe, LengthPrefix(SingleInstanceChannel.MaxMessageBytes + 1));
        await SendRawAsync(pipe, [.. LengthPrefix(5), .. "{oops"u8.ToArray()]);
        await SendRawAsync(pipe, [1, 2]);

        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["ok.lun"], "/")).ShouldBeTrue();
        received.Select(m => m.Args[0]).ShouldBe(["ok.lun"]);
    }

    [Fact]
    public async Task HandlerThatThrows_FailsThatForwardOnly()
    {
        var pipe = UniquePipe();
        var calls = 0;
        await using var listener = SingleInstanceChannel.Listen(pipe, _ =>
            ++calls == 1 ? throw new InvalidOperationException("boom") : Task.CompletedTask);
        await listener.WhenStartedAsync();

        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["a.lun"], "/")).ShouldBeFalse("no acknowledgement, so the start opens it itself");
        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["b.lun"], "/")).ShouldBeTrue();
        listener.IsListening.ShouldBeTrue();
    }

    [Fact]
    public async Task NullArguments_AreDropped()
    {
        var pipe = UniquePipe();
        var received = new TaskCompletionSource<LaunchMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var listener = SingleInstanceChannel.Listen(pipe, m => { received.TrySetResult(m); return Task.CompletedTask; });
        await listener.WhenStartedAsync();
        var json = """{"Args":[null,"a.lun"],"WorkingDirectory":"/"}"""u8.ToArray();

        await SendRawAsync(pipe, [.. LengthPrefix(json.Length), .. json]);

        (await received.Task.WaitAsync(TimeSpan.FromMilliseconds(DeliveryTimeoutMs))).Args.ShouldBe(["a.lun"]);
    }

    [Fact]
    public async Task WaitingInstance_TakesOver_WhenTheListenerExits()
    {
        var pipe = UniquePipe();
        var second = new TaskCompletionSource<LaunchMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstListener = SingleInstanceChannel.Listen(pipe, _ => Task.CompletedTask);
        (await firstListener.WhenStartedAsync()).ShouldBeTrue();
        await using var secondListener = SingleInstanceChannel.Listen(pipe, m => { second.TrySetResult(m); return Task.CompletedTask; },
            takeOverInterval: TimeSpan.FromMilliseconds(100));
        (await secondListener.WhenStartedAsync()).ShouldBeFalse();

        await firstListener.DisposeAsync();
        var deadline = DateTime.UtcNow.AddMilliseconds(DeliveryTimeoutMs);
        while (!secondListener.IsListening)
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "the waiting instance never took over");
            await Task.Delay(50);
        }

        SingleInstanceChannel.TryForward(pipe, new LaunchMessage(["a.lun"], "/")).ShouldBeTrue();
        (await second.Task.WaitAsync(TimeSpan.FromMilliseconds(DeliveryTimeoutMs))).Args.ShouldBe(["a.lun"]);
    }

    [Fact]
    public async Task Dispose_StopsPromptly()
    {
        var listener = SingleInstanceChannel.Listen(UniquePipe(), _ => Task.CompletedTask);
        await listener.WhenStartedAsync();
        // Allow scheduler contention while still detecting an uncancelled pipe wait.
        await listener.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(DeliveryTimeoutMs));
        listener.IsListening.ShouldBeFalse();
    }

    [Fact]
    public async Task Dispose_WaitingInstance_CancelsTakeOverDelay()
    {
        var pipe = UniquePipe();
        await using var owner = SingleInstanceChannel.Listen(pipe, _ => Task.CompletedTask);
        (await owner.WhenStartedAsync()).ShouldBeTrue();
        var waiting = SingleInstanceChannel.Listen(pipe, _ => Task.CompletedTask,
            takeOverInterval: TimeSpan.FromMinutes(1));
        (await waiting.WhenStartedAsync()).ShouldBeFalse();

        await waiting.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(DeliveryTimeoutMs));

        waiting.IsListening.ShouldBeFalse();
        owner.IsListening.ShouldBeTrue();
    }

    [Fact]
    public void OversizedRequest_IsNotSent()
    {
        var huge = new string('x', SingleInstanceChannel.MaxMessageBytes);

        SingleInstanceChannel.TryForward(UniquePipe(), new LaunchMessage([huge], "/")).ShouldBeFalse();
    }

    [Fact]
    public void PipeName_IsStablePerUser()
    {
        SingleInstanceChannel.PipeNameForCurrentUser.ShouldStartWith("lunima-");
        SingleInstanceChannel.PipeNameForCurrentUser.ShouldBe(SingleInstanceChannel.PipeNameForCurrentUser);
    }

    private static byte[] LengthPrefix(int length)
    {
        var prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, length);
        return prefix;
    }

    private static async Task SendRawAsync(string pipe, byte[] bytes)
    {
        await using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(DeliveryTimeoutMs);
        await client.WriteAsync(bytes);
        await client.FlushAsync();
    }
}
