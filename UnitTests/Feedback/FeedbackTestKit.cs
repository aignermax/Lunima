using CAP_Core;
using CAP_Core.Feedback;
using CAP_Core.Feedback.Nudge;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Feedback;

namespace UnitTests.Feedback;

/// <summary>Builds the feedback feature around fakes: no network, no browser, no real clock.</summary>
internal sealed class FeedbackTestKit
{
    public FeedbackTestKit(Func<MainViewModel?>? main = null, bool withRelay = false, ErrorConsoleService? console = null)
    {
        var source = main ?? (() => null);
        Main = () => { MainReads++; return source(); };
        Console = console ?? new ErrorConsoleService();
        Screenshot = new FeedbackScreenshotCapture(null, Main);
        Design = new FeedbackDesignSnapshot(Main);
        Diagnostics = new FeedbackDiagnosticsCollector(Console, new FeedbackEnvironment("9.9.9-test", "TestOS 1"), Main);
        Assembler = new FeedbackReportAssembler(Diagnostics, Screenshot, Design);
        Delivery = new FeedbackDelivery(DraftTransport, withRelay ? RelayTransport : null);
        Nudge = new FeedbackNudgeViewModel(new FeedbackNudgePolicy(Clock));
        ViewModel = new FeedbackViewModel(Assembler, Delivery, Nudge, Urls);
    }

    public Func<MainViewModel?> Main { get; }
    public ErrorConsoleService Console { get; }
    public ManualClock Clock { get; } = new();
    public RecordingLauncher Urls { get; } = new();
    public RecordingTransport RelayTransport { get; } = new(new FeedbackSendResult(FeedbackSendStatus.Created,
        "https://github.com/aignermax/Lunima/issues/4242"));
    public RecordingTransport DraftTransport { get; } = new(new FeedbackSendResult(FeedbackSendStatus.DraftOpened,
        GitHubIssueDraftUrl.NewIssueUrl + "?title=x"));
    public FeedbackScreenshotCapture Screenshot { get; }
    public FeedbackDesignSnapshot Design { get; }

    /// <summary>How often anything asked for the editor (design counts, design copy, canvas screenshot).</summary>
    public int MainReads { get; private set; }
    public FeedbackDiagnosticsCollector Diagnostics { get; }
    public FeedbackReportAssembler Assembler { get; }
    public FeedbackDelivery Delivery { get; }
    public FeedbackNudgeViewModel Nudge { get; }
    public FeedbackViewModel ViewModel { get; }

    /// <summary>Shell parts for UI flows.</summary>
    public FeedbackShellParts ShellParts => new(ViewModel, Screenshot, Console);
}

/// <summary>A transport that records every payload and answers with a fixed result.</summary>
internal sealed class RecordingTransport(FeedbackSendResult result) : IFeedbackTransport
{
    public List<FeedbackPayload> Sent { get; } = [];
    public FeedbackSendResult Result { get; set; } = result;
    public TaskCompletionSource? Gate { get; set; }

    public async Task<FeedbackSendResult> SendAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        Sent.Add(payload);
        if (Gate != null)
        {
            try { await Gate.Task.WaitAsync(cancellationToken); }
            catch (OperationCanceledException) { return FeedbackSendResult.Failed(FeedbackFailure.Cancelled); }
        }
        return Result;
    }
}

/// <summary>A clock tests move by hand.</summary>
internal sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Records URLs and folders instead of opening them.</summary>
internal sealed class RecordingLauncher : IUrlLauncher
{
    public List<string> Urls { get; } = [];
    public List<string> Folders { get; } = [];
    public bool FailOpen { get; set; }

    public void Open(string url)
    {
        Urls.Add(url);
        if (FailOpen)
            throw new InvalidOperationException("No browser in tests.");
    }

    public void OpenFileOrDirectory(string path) => Folders.Add(path);
    public void RevealInFileManager(string path) => Folders.Add(path);
}
