namespace CAP_Core.Feedback;

/// <summary>A prefilled "new issue" link and whether its body had to be shortened.</summary>
/// <param name="Url">The complete, percent-encoded link.</param>
/// <param name="BodyShortened">True when only the start of the body fits; the rest must be pasted.</param>
public sealed record GitHubIssueDraft(string Url, bool BodyShortened);

/// <summary>
/// Builds GitHub's prefilled "new issue" link. Browsers and GitHub reject very long links, so the
/// complete link is capped at <see cref="MaxUrlLength"/>; a longer body is cut at a character
/// boundary and ends with a note that the full report must be pasted from the saved copy.
/// A link can never carry files: attachments are always added by hand in this mode.
/// </summary>
public static class GitHubIssueDraftUrl
{
    /// <summary>GitHub's issue editor for the feedback repository.</summary>
    public const string NewIssueUrl = "https://github.com/" + FeedbackLimits.Repository + "/issues/new";

    /// <summary>Longest complete link Lunima opens.</summary>
    public const int MaxUrlLength = 8000;

    /// <summary>Appended to a shortened body (English, like every issue text).</summary>
    public const string ShortenedNote =
        "\n\n… (shortened to fit a browser link: paste the full report from report.md in the folder Lunima opened)";

    /// <summary>Builds the draft link for <paramref name="payload"/>.</summary>
    public static GitHubIssueDraft Build(FeedbackPayload payload)
    {
        var full = Compose(payload, payload.Body);
        if (full.Length <= MaxUrlLength)
            return new GitHubIssueDraft(full, false);
        var keep = LongestFittingPrefix(payload);
        return new GitHubIssueDraft(Compose(payload, Shorten(payload.Body, keep)), true);
    }

    private static string Compose(FeedbackPayload payload, string body) =>
        NewIssueUrl + "?title=" + Uri.EscapeDataString(payload.Title) +
        "&labels=" + Uri.EscapeDataString(string.Join(",", payload.Labels)) +
        "&body=" + Uri.EscapeDataString(body);

    private static string Shorten(string body, int keep)
    {
        if (keep > 0 && char.IsHighSurrogate(body[keep - 1]))
            keep--;
        return body[..keep] + ShortenedNote;
    }

    private static int LongestFittingPrefix(FeedbackPayload payload)
    {
        int low = 0, high = payload.Body.Length;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Compose(payload, Shorten(payload.Body, middle)).Length <= MaxUrlLength)
                low = middle;
            else
                high = middle - 1;
        }
        return low;
    }
}
