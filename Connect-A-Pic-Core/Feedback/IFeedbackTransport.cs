namespace CAP_Core.Feedback;

/// <summary>Delivers a reviewed payload. Called only after the user's explicit send.</summary>
public interface IFeedbackTransport
{
    /// <summary>Sends <paramref name="payload"/> exactly as built; never throws for delivery failures.</summary>
    Task<FeedbackSendResult> SendAsync(FeedbackPayload payload, CancellationToken cancellationToken);
}

/// <summary>How a send ended.</summary>
public enum FeedbackSendStatus
{
    /// <summary>The relay created the issue; <see cref="FeedbackSendResult.IssueUrl"/> links it.</summary>
    Created,
    /// <summary>A prefilled GitHub draft was opened in the browser; the user still submits it there.</summary>
    DraftOpened,
    /// <summary>Nothing was created; <see cref="FeedbackSendResult.Failure"/> says why.</summary>
    Failed,
}

/// <summary>Why a send failed, so the app can explain it in the user's language.</summary>
public enum FeedbackFailure
{
    /// <summary>No failure.</summary>
    None,
    /// <summary>No connection to the relay.</summary>
    Network,
    /// <summary>The relay did not answer in time.</summary>
    Timeout,
    /// <summary>The relay refused the report as invalid.</summary>
    Rejected,
    /// <summary>The report or an attachment is too large.</summary>
    TooLarge,
    /// <summary>Too many reports from this computer recently.</summary>
    RateLimited,
    /// <summary>The relay or GitHub failed.</summary>
    Server,
    /// <summary>The user cancelled.</summary>
    Cancelled,
    /// <summary>The browser could not be opened.</summary>
    BrowserUnavailable,
}

/// <summary>Outcome of <see cref="IFeedbackTransport.SendAsync"/>.</summary>
/// <param name="Status">Created, draft opened or failed.</param>
/// <param name="IssueUrl">Link to the created issue, or to the opened draft.</param>
/// <param name="Failure">Failure kind when <paramref name="Status"/> is Failed.</param>
/// <param name="Detail">Technical detail for the log (English), or null.</param>
/// <param name="ManualAttachments">Attachments the user must add by hand (draft transport).</param>
/// <param name="ManualFolder">Folder holding those attachments, or null.</param>
/// <param name="BodyShortened">True when the draft link carries a shortened body (full text in the folder or download).</param>
/// <param name="OfferedAsDownloads">True when the files were offered as browser downloads instead of a folder (web app).</param>
public sealed record FeedbackSendResult(FeedbackSendStatus Status, string? IssueUrl = null,
    FeedbackFailure Failure = FeedbackFailure.None, string? Detail = null,
    IReadOnlyList<FeedbackAttachment>? ManualAttachments = null, string? ManualFolder = null, bool BodyShortened = false,
    bool OfferedAsDownloads = false)
{
    /// <summary>A failed send.</summary>
    public static FeedbackSendResult Failed(FeedbackFailure failure, string? detail = null) =>
        new(FeedbackSendStatus.Failed, Failure: failure, Detail: detail);
}
