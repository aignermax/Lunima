using CAP_Core.Feedback;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>What the panel shows after a send: an honest message and which follow-ups apply.</summary>
public sealed class FeedbackOutcome
{
    /// <summary>Creates the outcome of <paramref name="result"/>.</summary>
    /// <param name="result">The transport's result.</param>
    /// <param name="viaRelay">True when the relay was used (a draft fallback can be offered on failure).</param>
    /// <remarks>
    /// After a timeout the relay may already have filed the issue, so no draft is offered then (it
    /// could become a second issue); Retry resends the same report id, which the relay files once.
    /// </remarks>
    public FeedbackOutcome(FeedbackSendResult result, bool viaRelay)
    {
        Result = result;
        Message = Describe(result);
        CanFallBackToDraft = viaRelay && result.Status == FeedbackSendStatus.Failed
            && result.Failure is not (FeedbackFailure.Cancelled or FeedbackFailure.Timeout);
    }

    /// <summary>The transport's result.</summary>
    public FeedbackSendResult Result { get; }

    /// <summary>The message for the user.</summary>
    public string Message { get; }

    /// <summary>True when the relay created the issue.</summary>
    public bool IsCreated => Result.Status == FeedbackSendStatus.Created;

    /// <summary>True when a browser draft was opened.</summary>
    public bool IsDraft => Result.Status == FeedbackSendStatus.DraftOpened;

    /// <summary>True when nothing was sent.</summary>
    public bool IsFailed => Result.Status == FeedbackSendStatus.Failed;

    /// <summary>True when Retry makes sense.</summary>
    public bool CanRetry => IsFailed;

    /// <summary>True when "Open GitHub draft instead" is offered.</summary>
    public bool CanFallBackToDraft { get; }

    /// <summary>True when the created issue (or the draft) can be opened again.</summary>
    public bool HasIssueLink => IsCreated && Result.IssueUrl != null;

    /// <summary>True when a folder with files to attach by hand exists.</summary>
    public bool HasFolder => Result.ManualFolder != null;

    private static string Describe(FeedbackSendResult result) => result.Status switch
    {
        FeedbackSendStatus.Created => string.Format(Translate("Feedback.Created"), IssueNumber(result.IssueUrl)),
        FeedbackSendStatus.DraftOpened => DescribeDraft(result),
        _ => Translate(FailureKey(result.Failure)),
    };

    private static string DescribeDraft(FeedbackSendResult result)
    {
        var message = Translate("Feedback.DraftOpened");
        if (result.ManualAttachments is { Count: > 0 } files)
            message += " " + string.Format(Translate(result.OfferedAsDownloads ? "Feedback.DraftAddDownloads" : "Feedback.DraftAttachByHand"),
                string.Join(", ", files.Select(f => f.FileName)));
        if (result.BodyShortened)
            message += " " + Translate(result.OfferedAsDownloads ? "Feedback.DraftPasteFromDownload" : "Feedback.DraftPasteFullReport");
        return message;
    }

    private static string IssueNumber(string? url) =>
        url?.TrimEnd('/').Split('/').LastOrDefault() is { Length: > 0 } last && last.All(char.IsAsciiDigit) ? "#" + last : url ?? "";

    private static string FailureKey(FeedbackFailure failure) => failure switch
    {
        FeedbackFailure.Network => "Feedback.FailedNetwork",
        FeedbackFailure.Timeout => "Feedback.FailedTimeout",
        FeedbackFailure.Rejected => "Feedback.FailedRejected",
        FeedbackFailure.TooLarge => "Feedback.FailedTooLarge",
        FeedbackFailure.RateLimited => "Feedback.FailedRateLimited",
        FeedbackFailure.Cancelled => "Feedback.Cancelled",
        FeedbackFailure.BrowserUnavailable => "Feedback.FailedBrowser",
        _ => "Feedback.FailedServer",
    };

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
