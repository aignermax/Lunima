namespace CAP_Core.Feedback;

/// <summary>Hands a reviewed draft to a destination without submitting it.</summary>
public interface IFeedbackTransport
{
    /// <summary>Whether the complete draft fits this destination.</summary>
    bool CanOpen(FeedbackDraft draft);

    /// <summary>Opens the complete draft; throws when the handoff fails.</summary>
    void OpenDraft(FeedbackDraft draft);

    /// <summary>Opens an empty draft for manually pasting a retained report.</summary>
    void OpenEmptyDraft();
}
