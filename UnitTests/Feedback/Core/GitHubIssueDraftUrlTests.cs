using CAP_Core.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Core;

/// <summary>The browser fallback link: complete when it fits, shortened with a note when not.</summary>
public class GitHubIssueDraftUrlTests
{
    private static FeedbackPayload Payload(string text, FeedbackCategory category = FeedbackCategory.Bug) =>
        FeedbackPayloadBuilder.Build(new FeedbackReport(Guid.NewGuid(), category, text));

    [Fact]
    public void ShortReport_FitsCompletely_WithTitleLabelsAndBody()
    {
        var payload = Payload("Route stays red & blue");

        var draft = GitHubIssueDraftUrl.Build(payload);

        draft.BodyShortened.ShouldBeFalse();
        draft.Url.ShouldStartWith(GitHubIssueDraftUrl.NewIssueUrl + "?title=");
        draft.Url.ShouldContain("labels=user-feedback%2Cbug");
        Uri.UnescapeDataString(draft.Url).ShouldContain(payload.Body);
        draft.Url.ShouldNotContain(" ");
    }

    [Theory]
    [InlineData('x')]
    [InlineData('é')]
    [InlineData('漢')]
    public void LongReport_IsShortenedBelowTheLimit_WithAnExplicitNote(char filler)
    {
        var payload = Payload(new string(filler, FeedbackLimits.MaxTextCharacters));

        var draft = GitHubIssueDraftUrl.Build(payload);

        draft.BodyShortened.ShouldBeTrue();
        draft.Url.Length.ShouldBeLessThanOrEqualTo(GitHubIssueDraftUrl.MaxUrlLength);
        draft.Url.Length.ShouldBeGreaterThan(GitHubIssueDraftUrl.MaxUrlLength - 200, "the link should use the room it has");
        Uri.UnescapeDataString(draft.Url).ShouldEndWith(GitHubIssueDraftUrl.ShortenedNote);
    }

    [Fact]
    public void Shortening_NeverSplitsASurrogatePair()
    {
        var payload = Payload(string.Concat(Enumerable.Repeat("😀", FeedbackLimits.MaxTextCharacters / 2)));

        var draft = GitHubIssueDraftUrl.Build(payload);

        draft.BodyShortened.ShouldBeTrue();
        Should.NotThrow(() => Uri.UnescapeDataString(draft.Url));
        Uri.UnescapeDataString(draft.Url).ShouldNotContain("\uFFFD");
    }
}
