using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using Shouldly;

namespace UnitTests.Feedback;

public sealed class GitHubFeedbackTransportTests
{
    [Fact]
    public void UrlBoundaryIncludesEncodedTitleBodyAndBaseUrl()
    {
        var launcher = new FeedbackJourneyFixture.RecordingLauncher();
        var transport = new GitHubFeedbackTransport(launcher);
        var overhead = (GitHubFeedbackTransport.DraftUrl + "?title=&body=").Length;
        var body = new string('a', GitHubFeedbackTransport.MaximumUrlLength - overhead);
        transport.CanOpen(new("", body[..^1])).ShouldBeTrue();
        transport.CanOpen(new("", body)).ShouldBeTrue();
        transport.OpenDraft(new("", body));
        launcher.Calls.Single().Length.ShouldBe(GitHubFeedbackTransport.MaximumUrlLength);
        transport.CanOpen(new("", body + "a")).ShouldBeFalse();
        transport.CanOpen(new("", new string('路', body.Length / 2))).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => transport.OpenDraft(new("", body + "a")));
        launcher.Calls.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("Bug")]
    [InlineData("Idea")]
    [InlineData("Praise")]
    public void PayloadIncludesOnlyRequestedMetadata(string category)
    {
        FeedbackReport.Create(category, "Exact text", null, null)
            .ShouldBe(new FeedbackDraft($"Lunima — {category}", "Exact text"));
        FeedbackReport.Create(category, "Exact text", "1.2.3", "Test OS").Body
            .ShouldBe("Exact text\n\nLunima: 1.2.3\nOS: Test OS");
    }
}
