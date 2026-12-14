using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>Opens GitHub's issue editor with exactly the reviewed title and body.</summary>
public sealed class GitHubFeedbackTransport(IUrlLauncher launcher) : IFeedbackTransport
{
    /// <summary>The issue editor; opening it never submits an issue.</summary>
    public const string DraftUrl = "https://github.com/aignermax/Lunima/issues/new";
    /// <summary>Maximum length of the complete percent-encoded browser URL.</summary>
    public const int MaximumUrlLength = 8000;

    private static string Encode(FeedbackDraft draft) =>
        $"{DraftUrl}?title={Uri.EscapeDataString(draft.Title)}&body={Uri.EscapeDataString(draft.Body)}";

    /// <inheritdoc/>
    public bool CanOpen(FeedbackDraft draft) => draft.Title.Length + draft.Body.Length <= MaximumUrlLength
        && Encode(draft).Length <= MaximumUrlLength;

    /// <inheritdoc/>
    public void OpenDraft(FeedbackDraft draft)
    {
        if (!CanOpen(draft)) throw new InvalidOperationException("The complete feedback draft exceeds the URL limit.");
        launcher.Open(Encode(draft));
    }

    /// <inheritdoc/>
    public void OpenEmptyDraft() => launcher.Open(DraftUrl);
}
