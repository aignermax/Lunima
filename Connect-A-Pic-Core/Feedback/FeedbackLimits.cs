namespace CAP_Core.Feedback;

/// <summary>
/// Size limits shared by the app, the agent bridge and the relay
/// (<c>tools/feedback-relay/src/limits.js</c> mirrors them; keep both in step).
/// </summary>
public static class FeedbackLimits
{
    /// <summary>Longest report text the user can send.</summary>
    public const int MaxTextCharacters = 10_000;

    /// <summary>Longest issue title; longer first lines are shortened with an ellipsis.</summary>
    public const int MaxTitleCharacters = 90;

    /// <summary>Longest issue body the relay accepts (GitHub allows 65,536).</summary>
    public const int MaxBodyCharacters = 60_000;

    /// <summary>Largest single attachment.</summary>
    public const int MaxAttachmentBytes = 5 * 1024 * 1024;

    /// <summary>Largest sum of all attachments.</summary>
    public const int MaxTotalAttachmentBytes = 8 * 1024 * 1024;

    /// <summary>Error-console lines included in diagnostics.</summary>
    public const int MaxLogLines = 20;

    /// <summary>Characters kept per log line.</summary>
    public const int MaxLogLineCharacters = 300;

    /// <summary>Label every feedback issue carries.</summary>
    public const string FeedbackLabel = "user-feedback";

    /// <summary>Additional label for bug reports.</summary>
    public const string BugLabel = "bug";

    /// <summary>Repository the issues are filed in.</summary>
    public const string Repository = "aignermax/Lunima";
}
