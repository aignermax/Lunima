using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

/// <summary>The run heartbeat goes through an injectable ticker instead of a UI-thread timer.</summary>
public class FdtdLiveStatusRunnerTests
{
    private sealed class ManualTicker : IUiTicker
    {
        public Action? Tick { get; private set; }
        public TimeSpan Interval { get; private set; }
        public bool Stopped { get; private set; }

        public IDisposable Start(TimeSpan interval, Action tick)
        {
            Interval = interval;
            Tick = tick;
            return new Handle(this);
        }

        private sealed class Handle(ManualTicker owner) : IDisposable
        {
            public void Dispose() => owner.Stopped = true;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Heartbeat_ReportsElapsedTime_AndStopsWhenTheSolveEnds(bool hasWarning)
    {
        var ticker = new ManualTicker();
        var solve = new TaskCompletionSource<FdtdSMatrixResult>();
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns(solve.Task);
        var statuses = new List<string>();
        var elapsed = new List<TimeSpan>();

        var assumption = new FdtdPortWidthWarning("in", 0.5);
        var warning = FdtdGeometryWarningText.Format(assumption);
        var request = new FdtdSMatrixRequest { GeometryWarnings = hasWarning ? [assumption] : [] };
        var run = new FdtdLiveStatusRunner(ticker).RunAsync(service.Object, request, "Base",
            () => true, statuses.Add, elapsed.Add, CancellationToken.None);

        statuses.ShouldBe(new[] { hasWarning ? "Base…\n" + warning : "Base…" });
        ticker.Interval.ShouldBe(TimeSpan.FromSeconds(1));
        ticker.Tick.ShouldNotBeNull();
        ticker.Tick!();
        statuses.Count.ShouldBe(2);
        statuses[1].ShouldContain("Base");
        if (hasWarning) statuses[1].ShouldEndWith(warning);
        elapsed.Count.ShouldBe(1);
        ticker.Stopped.ShouldBeFalse();

        solve.SetResult(new FdtdSMatrixResult { Success = true });
        (await run).Success.ShouldBeTrue();
        ticker.Stopped.ShouldBeTrue();
        ticker.Tick!();
        statuses.Count.ShouldBe(2, "a tick after the solve ended must not publish");
    }

    [Fact]
    public async Task Heartbeat_DoesNotPublish_WhenThePublicationScopeIsGone()
    {
        var ticker = new ManualTicker();
        var service = new Mock<IFdtdSMatrixService>();
        var solve = new TaskCompletionSource<FdtdSMatrixResult>();
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .Returns(solve.Task);
        var statuses = new List<string>();

        var run = new FdtdLiveStatusRunner(ticker).RunAsync(service.Object, new FdtdSMatrixRequest(), "Base",
            () => false, statuses.Add, _ => { }, CancellationToken.None);
        ticker.Tick!();

        statuses.ShouldBe(new[] { "Base…" });
        solve.SetResult(new FdtdSMatrixResult { Success = false });
        await run;
        ticker.Stopped.ShouldBeTrue();
    }
}
